// No NVIDIA driver is required. Build using an x64 Native Tools prompt:
// cl /nologo /LD tests\NvidiaDriverFixture.cpp /link /OUT:NvidiaDriverFixture.dll
// SensorSourcesTests.exe <absolute-path-to-NvidiaDriverFixture.dll>
#include <cstdint>
#include <cstring>

using U32 = std::uint32_t;
using U64 = std::uint64_t;
using Handle = void*;
#define EXPORT extern "C" __declspec(dllexport)
static Handle gpu(int index) { return reinterpret_cast<Handle>(index+1); }
static int ok() { return 0; }
static int physical(Handle* devices, int* count) {
    devices[0] = gpu(0);
#ifdef NVIDIA_SINGLE_GPU_FIXTURE
    *count = 1;
#else
    devices[1] = gpu(1);
    *count = 2;
#endif
    return 0;
}
static int name(Handle, char* value) {
    std::memcpy(value, "GeForce RTX 4080", sizeof("GeForce RTX 4080"));
    return 0;
}
struct LogicalGpu {
    U32 version;
    U64* adapterId;
    U32 physicalCount;
    Handle handles[64];
    U32 reserved[8];
};
static_assert(sizeof(LogicalGpu) == 568, "NVAPI logical GPU V1");
static int logical(Handle physicalGpu, Handle* logicalGpu) { *logicalGpu = physicalGpu; return 0; }
static int logicalInfo(Handle device, LogicalGpu* data) {
    if (data->version != (sizeof(LogicalGpu) | (1u<<16))) return -1;
    *data->adapterId = (device == gpu(0)) ? 0x41 : 0x42;
    data->physicalCount = 1;
    data->handles[0] = device;
    return 0;
}
struct Memory {
    U32 version;
    U64 dedicated, available, system, shared, currentAvailable, evicted, evictions, promoted, promotions;
};
static_assert(sizeof(Memory) == 80, "NVAPI memory V1");
static int memory(Handle device, Memory* data) {
#ifdef NVIDIA_SINGLE_GPU_FIXTURE
    // Exercise the NVML fallback when NVAPI cannot provide memory.
    return -1;
#endif
    if (data->version != (sizeof(Memory) | (1u<<16))) return -1;
    const U64 gib = 1ull << 30;
    data->dedicated = 16*gib;
    data->available = 15*gib;
    data->currentAvailable = ((device == gpu(0)) ? 12 : 8)*gib;
    return 0;
}
struct Thermal { U32 version, mask; int reserved[8], temperatures[32]; };
static_assert(sizeof(Thermal) == 168, "NVAPI thermal V2");
static int thermal(Handle device, Thermal* data) {
    if (data->version != (sizeof(Thermal) | (2u<<16)) || data->mask >= 8 || data->mask == 0) return -1;
    if (data->mask & 2) data->temperatures[1] = ((device == gpu(0)) ? 77 : 92)*256;
    return 0;
}
EXPORT Handle nvapi_QueryInterface(U32 id) {
    switch (id) {
    case 0x0150e828: case 0xd22bdd7e: return reinterpret_cast<Handle>(ok);
    case 0xe5ac921f: return reinterpret_cast<Handle>(physical);
    case 0xceee8e9f: return reinterpret_cast<Handle>(name);
    case 0xadd604d1: return reinterpret_cast<Handle>(logical);
    case 0x842b066e: return reinterpret_cast<Handle>(logicalInfo);
    case 0xc0599498: return reinterpret_cast<Handle>(memory);
    case 0x65fe3aad: return reinterpret_cast<Handle>(thermal);
    default: return nullptr;
    }
}
EXPORT int nvmlInit_v2() { return 0; }
EXPORT int nvmlShutdown() { return 0; }
EXPORT int nvmlDeviceGetCount_v2(U32* count) { *count = 1; return 0; }
EXPORT int nvmlDeviceGetHandleByIndex_v2(U32 index, Handle* value) { *value = gpu(index); return index == 0 ? 0 : 2; }
EXPORT int nvmlDeviceGetName(Handle, char* value, U32 length) {
    const char model[] = "NVIDIA GeForce RTX 4080";
    if (length < sizeof(model)) return 7;
    std::memcpy(value, model, sizeof(model));
    return 0;
}
EXPORT int nvmlDeviceGetPowerUsage(Handle, U32*) { return 3; }
EXPORT int nvmlDeviceGetTemperature(Handle, U32, U32* value) { *value = 44; return 0; }
EXPORT int nvmlDeviceGetClockInfo(Handle, U32 kind, U32* value) { *value = kind == 2 ? 1200 : 2100; return 0; }
struct NvmlMemory { U64 total, free, used; };
EXPORT int nvmlDeviceGetMemoryInfo(Handle, NvmlMemory* value) {
    const U64 gib = 1ull << 30;
    value->total = 16*gib; value->free = 12*gib; value->used = 4*gib;
    return 0;
}
struct Field { U32 id, scope; std::int64_t timestamp, latency; int type, status; U64 value; };
static_assert(sizeof(Field) == 40, "NVML field query");
EXPORT int nvmlDeviceGetFieldValues(Handle, int count, Field* data) {
    if (count != 1 || data->id != 185 || data->scope != 0) return 2;
    data->type = 1;
    data->status = 0;
    data->value = 94250;
    return 0;
}
