"""Build the same per-user MSI on a cloud Linux builder using msitools 0.106."""
import argparse
from pathlib import Path
import subprocess
import tempfile
import xml.etree.ElementTree as ET

import pefile  # Linux build dependency: pefile==2024.8.26

NS = {"w": "http://schemas.microsoft.com/wix/2006/wi"}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    source, output = args.source.resolve(), args.output.resolve()
    tree = ET.parse(source)
    product = tree.find("w:Product", NS)
    sequence = product.find("w:InstallExecuteSequence", NS)
    package = product.find("w:Package", NS)
    if package.attrib.pop("InstallPrivileges") != "limited" or package.get("InstallScope") != "perUser":
        raise ValueError("Cross-build supports per-user packages only")
    upgrade = product.find("w:MajorUpgrade", NS)
    if upgrade.attrib.pop("Schedule") != "afterInstallInitialize":
        raise ValueError("Unexpected upgrade schedule")
    # wixl 0.106 lacks BinaryKey/ExeCommand and the MajorUpgrade Schedule attribute.
    # Materialize just these authored rows, retaining their exact transaction order.
    sql = []
    def quote(value):
        return "'" + value.replace("'", "''") + "'"
    for action in product.findall("w:CustomAction", NS):
        if action.get("Id") == "SetAppDirectory":
            sql.append("INSERT INTO `CustomAction` (`Action`, `Type`, `Source`, `Target`) VALUES ('SetAppDirectory', 35, %s, %s)" %
                       (quote(action.attrib["Directory"]), quote(action.attrib["Value"])))
            product.remove(action)
            continue
        if action.get("Execute") != "immediate" or action.get("Return") != "check":
            raise ValueError("Unsupported custom action: " + action.get("Id"))
        name = action.get("Id")
        sql.append("INSERT INTO `CustomAction` (`Action`, `Type`, `Source`, `Target`) VALUES (%s, 2, %s, %s)" %
                   (quote(name), quote(action.attrib["BinaryKey"]), quote(action.attrib["ExeCommand"])))
        product.remove(action)
    # WiX light harvests these automatically. MSI otherwise treats the payload as
    # unversioned and can keep the older binaries when migrating a script install.
    for item in product.findall(".//w:File", NS):
        path = source.parent / item.attrib["Source"]
        if path.suffix.lower() not in (".exe", ".dll"):
            continue
        with pefile.PE(str(path)) as pe:
            info = pe.VS_FIXEDFILEINFO[0]
            high, low = info.FileVersionMS, info.FileVersionLS
        version = "%d.%d.%d.%d" % (high >> 16, high & 65535, low >> 16, low & 65535)
        sql.append("UPDATE `File` SET `Version` = %s WHERE `File` = %s" %
                   (quote(version), quote(item.attrib["Id"])))
        sql.append("DELETE FROM `MsiFileHash` WHERE `File_` = %s" % quote(item.attrib["Id"]))
    # WiX will put RemoveExistingProducts inside the rollback transaction. Match it exactly.
    sql.append("UPDATE `InstallExecuteSequence` SET `Sequence` = 1501 WHERE `Action` = 'RemoveExistingProducts'")
    ET.register_namespace("", NS["w"])
    with tempfile.NamedTemporaryFile(dir=source.parent, suffix=".wxs") as reduced:
        tree.write(reduced.name, encoding="utf-8", xml_declaration=True)
        subprocess.run(["wixl", "-a", "x64", "-o", output, Path(reduced.name).name], cwd=source.parent, check=True)
    for statement in sql:
        subprocess.run(["msibuild", output, "-q", statement], check=True)
    summary = subprocess.check_output(["msiinfo", "suminfo", output], text=True)
    if "Source: 10 (a)" not in summary or "Template: x64;1033" not in summary:
        raise RuntimeError("Expected x64 compressed MSI with LUA (standard user) summary flag")
    if "ALLUSERS\t" in subprocess.check_output(["msiinfo", "export", output, "Property"], text=True):
        raise RuntimeError("Unexpected machine installation scope")
    actual = subprocess.check_output(["msiinfo", "export", output, "InstallExecuteSequence"], text=True)
    if "RemoveExistingProducts\t\t1501" not in actual:
        raise RuntimeError("Previous installation must be removable inside the rollback transaction")
    actions = subprocess.check_output(["msiinfo", "export", output, "CustomAction"], text=True)
    for item in sequence.findall("w:Custom", NS):
        if item.get("Action") == "SetAppDirectory":
            if "SetAppDirectory\t35\tAppDir\t[LocalAppDataFolder]Programs\\EmberRGB" not in actions:
                raise RuntimeError("Wrong install directory action")
            continue
        if item.get("Action") + "\t2\tLifecycle\t" not in actions:
            raise RuntimeError("Missing lifecycle action " + item.get("Action"))


if __name__ == "__main__":
    main()
