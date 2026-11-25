"""Write the WiX 3 product from an isolated, already validated package directory."""
import argparse
import os
from pathlib import Path
import re
import uuid
import xml.etree.ElementTree as ET

NAMESPACE = "http://schemas.microsoft.com/wix/2006/wi"
UPGRADE = uuid.UUID("85ada6d2-bf2d-4808-91d2-3d60e8cdbefb")


def identity(name):
    return str(uuid.uuid5(UPGRADE, name.casefold())).upper()


def ident(name):
    return "Id" + identity(name).replace("-", "")


def validate_directory_cleanup(product):
    """Apply ICE64's cleanup requirement to every authored profile directory except shared Programs."""
    local = product.find(".//Directory[@Id='LocalAppDataFolder']")
    shared = local.find("Directory[@Id='LocalPrograms']")
    if shared is None or shared.get("Name") != "Programs" or shared.find("Component") is not None:
        raise ValueError("Shared LocalAppData/Programs must be a path container only")
    if shared.find("Directory[@Id='AppDir']").get("Name") != "EmberRGB":
        raise ValueError("Unexpected legacy installation directory")
    standard = {"TARGETDIR", "LocalAppDataFolder", "ProgramMenuFolder"}
    required = {d.attrib["Id"] for d in product.iter("Directory")} - standard - {"LocalPrograms"}
    removed = set()
    for directory in product.iter("Directory"):
        for removal in directory.findall("Component/RemoveFolder"):
            if removal.get("On") in {"uninstall", "both"}:
                removed.add(removal.get("Directory", directory.attrib["Id"]))
    if removed != required:
        raise ValueError("Every owned directory must have an uninstall row; shared directories must have none")


def write_product(payload, maintenance, version, output):
    if not re.fullmatch(r"\d+\.\d+\.\d+", version):
        raise ValueError("Expected a three-part MSI version")
    required = ["EmberRGB.exe", "EmberRGB.Network.exe", "EmberRGB.HomeAssistant.exe",
                "EmberRGB.Update.exe", "AmbientLite/AmbientLite.exe", "LICENSE",
                "THIRD-PARTY-NOTICES.md", "AmbientLite/LICENSE", "AmbientLite/installed.marker"]
    if not all((payload / name).is_file() for name in required):
        raise ValueError("Incomplete EmberRGB payload")

    def element(parent, tag, **attributes):
        return ET.SubElement(parent, tag, attributes)

    def source(path):
        return os.path.relpath(path, output.parent)

    root = ET.Element("Wix", xmlns=NAMESPACE)
    product = element(root, "Product", Id=identity("product/" + version), Name="EmberRGB",
                      Language="1033", Version=version, Manufacturer="AlbinoPriest",
                      UpgradeCode=str(UPGRADE).upper())
    element(product, "Package", InstallerVersion="500", Compressed="yes",
            InstallScope="perUser", InstallPrivileges="limited", Description="EmberRGB per-user installation")
    element(product, "Media", Id="1", Cabinet="payload.cab", EmbedCab="yes")
    element(product, "MajorUpgrade", Schedule="afterInstallInitialize",
            DowngradeErrorMessage="A newer version of EmberRGB is already installed.")
    element(product, "Property", Id="MSIRESTARTMANAGERCONTROL", Value="Disable")
    element(product, "Property", Id="ARPNOMODIFY", Value="1")
    element(product, "Property", Id="ARPURLINFOABOUT", Value="https://github.com/AlbinoPriest/ember-rgb")
    element(product, "Condition", Message="EmberRGB requires 64-bit Windows 10 or later.").text = "Installed OR (VersionNT64 >= 603)"
    target = element(product, "Directory", Id="TARGETDIR", Name="SourceDir")
    local = element(target, "Directory", Id="LocalAppDataFolder")
    programs = element(local, "Directory", Id="LocalPrograms", Name="Programs")
    app = element(programs, "Directory", Id="AppDir", Name="EmberRGB")
    menu = element(target, "Directory", Id="ProgramMenuFolder")
    feature = element(product, "Feature", Id="Complete", Title="EmberRGB", Level="1")
    directories = {Path("."): app}

    def component(directory, name):
        key = ident("component/" + name)
        comp = element(directory, "Component", Id=key, Guid=identity("component/" + name), Win64="yes")
        # An HKCU key path also lets MSI distinguish per-user component registrations.
        element(comp, "RegistryValue", Root="HKCU", Key=r"Software\EmberRGB\Installer\Files",
                Name=key, Value="1", Type="integer", KeyPath="yes")
        element(feature, "ComponentRef", Id=key)
        return comp

    for item in sorted(payload.rglob("*")):
        rel = item.relative_to(payload)
        if item.is_symlink():
            raise ValueError("Package contains a redirected path: " + str(rel))
        if item.is_dir():
            directories[rel] = element(directories[rel.parent], "Directory",
                                       Id=ident("dir/" + rel.as_posix()), Name=item.name)
        elif item.is_file():
            name = rel.as_posix()
            comp = component(directories[rel.parent], name)
            element(comp, "File", Id=ident("file/" + name), Name=item.name, Source=source(item))
    for rel, directory in directories.items():
        folder = component(directory, "folder/" + rel.as_posix())
        element(folder, "RemoveFolder", Id=ident("empty/" + rel.as_posix()), On="uninstall")
    shortcut = component(menu, "Start Menu shortcut")
    element(shortcut, "Shortcut", Id="EmberStartMenu", Name="EmberRGB", Target="[AppDir]EmberRGB.exe",
            WorkingDirectory="AppDir", Description="Monitoring, lighting and PC controls")
    # The MSI caches this helper with the package for uninstall even after payload damage.
    element(product, "Binary", Id="Lifecycle", SourceFile=source(maintenance))
    sequence = element(product, "InstallExecuteSequence")
    for action, args, condition, when, order in [
        ("CheckRunning", 'check "[UILevel]"', "1", "Before", "InstallValidate"),
        ("PreflightIntegrations", 'preflight "[UILevel]"', 'REMOVE="ALL" AND NOT UPGRADINGPRODUCTCODE',
         "After", "InstallValidate"),
        ("RemoveUserState", 'cleanup "[UILevel]" "[EMBER_REMOVE_SETTINGS]"',
         'REMOVE="ALL" AND NOT UPGRADINGPRODUCTCODE', "After", "InstallFinalize"),
    ]:
        element(product, "CustomAction", Id=action, BinaryKey="Lifecycle", ExeCommand=args,
                Execute="immediate", Return="check")
        element(sequence, "Custom", Action=action, **{when: order}).text = condition
    validate_directory_cleanup(product)
    ET.indent(root)
    ET.ElementTree(root).write(output, encoding="utf-8", xml_declaration=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    for arg in ["payload", "maintenance", "version", "output"]:
        parser.add_argument(arg)
    args = parser.parse_args()
    write_product(Path(args.payload).resolve(), Path(args.maintenance).resolve(),
                  args.version, Path(args.output).resolve())
