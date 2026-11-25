// Compile only in an x64 Native Tools Command Prompt with a Windows SDK
// exposing WDDM 2.4 (Windows 10 version 1803) or later. No GPU is required.
// cl /nologo /c tests\WddmAbi.cpp
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <winternl.h>
#include <d3dkmthk.h>
#include <stddef.h>

static_assert(sizeof(void*) == 8, "EmberRGB ships x64");
static_assert(DXGKDDI_INTERFACE_VERSION >= DXGKDDI_INTERFACE_VERSION_WDDM2_4,
              "WDDM 2.4 telemetry requires Windows 10 1803 SDK headers or newer");

static_assert(KMTQAITYPE_UMDRIVERNAME == 1, "user-mode driver filename query");
static_assert(KMTUMDVERSION_DX11 == 2, "D3D11 user-mode driver");
static_assert(MAX_PATH == 260, "user-mode driver filename capacity");
static_assert(KMTQAITYPE_NODEMETADATA == 25, "node metadata query");
static_assert(KMTQAITYPE_PHYSICALADAPTERCOUNT == 30, "physical adapter count query");
static_assert(KMTQAITYPE_NODEPERFDATA == 61, "node performance query");
static_assert(KMTQAITYPE_ADAPTERPERFDATA == 62, "adapter performance query");
static_assert(KMTQAITYPE_ADAPTERPERFDATA_CAPS == 63, "adapter capabilities query");
static_assert(DXGK_ENGINE_TYPE_3D == 1, "graphics engine kind");

#define CHECK_SIZE(type, size) static_assert(sizeof(type) == (size), #type " size")
#define CHECK_OFFSET(type, field, offset) static_assert(offsetof(type, field) == (offset), #type "." #field)

CHECK_SIZE(D3DKMT_OPENADAPTERFROMLUID, 12);
CHECK_OFFSET(D3DKMT_OPENADAPTERFROMLUID, AdapterLuid, 0);
CHECK_OFFSET(LUID, LowPart, 0);
CHECK_OFFSET(LUID, HighPart, 4);
CHECK_OFFSET(D3DKMT_OPENADAPTERFROMLUID, hAdapter, 8);
CHECK_SIZE(D3DKMT_CLOSEADAPTER, 4);
CHECK_OFFSET(D3DKMT_CLOSEADAPTER, hAdapter, 0);
CHECK_SIZE(D3DKMT_QUERYADAPTERINFO, 24);
CHECK_OFFSET(D3DKMT_QUERYADAPTERINFO, hAdapter, 0);
CHECK_OFFSET(D3DKMT_QUERYADAPTERINFO, Type, 4);
CHECK_OFFSET(D3DKMT_QUERYADAPTERINFO, pPrivateDriverData, 8);
CHECK_OFFSET(D3DKMT_QUERYADAPTERINFO, PrivateDriverDataSize, 16);

CHECK_SIZE(D3DKMT_UMDFILENAMEINFO, 524);
CHECK_OFFSET(D3DKMT_UMDFILENAMEINFO, Version, 0);
CHECK_OFFSET(D3DKMT_UMDFILENAMEINFO, UmdFileName, 4);

CHECK_SIZE(D3DKMT_PHYSICAL_ADAPTER_COUNT, 4);
CHECK_OFFSET(D3DKMT_PHYSICAL_ADAPTER_COUNT, Count, 0);
CHECK_SIZE(D3DKMT_NODEMETADATA, 78); // d3dkmdt.h packs this query to one-byte alignment.
CHECK_OFFSET(D3DKMT_NODEMETADATA, NodeOrdinalAndAdapterIndex, 0);
CHECK_OFFSET(D3DKMT_NODEMETADATA, NodeData, 4);
CHECK_OFFSET(DXGK_NODEMETADATA, EngineType, 0);
CHECK_SIZE(D3DKMT_NODE_PERFDATA, 56);
CHECK_OFFSET(D3DKMT_NODE_PERFDATA, NodeOrdinal, 0);
CHECK_OFFSET(D3DKMT_NODE_PERFDATA, PhysicalAdapterIndex, 4);
CHECK_OFFSET(D3DKMT_NODE_PERFDATA, Frequency, 8);
CHECK_SIZE(D3DKMT_ADAPTER_PERFDATA, 64);
CHECK_OFFSET(D3DKMT_ADAPTER_PERFDATA, PhysicalAdapterIndex, 0);
CHECK_OFFSET(D3DKMT_ADAPTER_PERFDATA, MemoryFrequency, 8);
CHECK_OFFSET(D3DKMT_ADAPTER_PERFDATA, FanRPM, 48);
CHECK_OFFSET(D3DKMT_ADAPTER_PERFDATA, Temperature, 56);
CHECK_SIZE(D3DKMT_ADAPTER_PERFDATACAPS, 40);
CHECK_OFFSET(D3DKMT_ADAPTER_PERFDATACAPS, PhysicalAdapterIndex, 0);
CHECK_OFFSET(D3DKMT_ADAPTER_PERFDATACAPS, MaxFanRPM, 24);
