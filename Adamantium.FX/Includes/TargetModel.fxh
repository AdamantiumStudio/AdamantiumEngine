// What the effects write once for two targets: Vulkan, where the macros below are the plain code, and WebGPU (WGSL,
// ADAMANTIUM_WGSL). WebGPU has neither pointers nor 8-bit types, so there every buffer read through a pointer is a range
// of one storage buffer, DeviceMemory in group 1, and an address is a byte offset into it. What a pointer reads keeps its
// Vulkan layout, and a pointer the effect is given takes the same eight bytes of the constant buffer, so the C# side
// writes the same bytes. A POINTER(T) inside a record sits at an offset that is a multiple of 8, as Vulkan aligns it.
//   POINTER(T)                  a pointer to T: a local, a parameter, a static, a member of a record in memory
//   POINTER_PARAMETER(T, Name)  a pointer the effect is given, declared at file scope
//   ATOMIC_ADD(pointer, index, value, before)
//                               adds to a uint many threads count in; before gets what it was
// Only a compute shader writes through a pointer: compiled for WGSL it sees ADAMANTIUM_COMPUTE, and the memory is then
// one array of atomic words, as WGSL lets a buffer be bound once where it is written.
//   COLOR_BYTES                 straight RGBA in four bytes; COLOR_OF(bytes) is the float4 of them, each 0..255, and the
//                               only way to read them: on WebGPU they are a struct, so float4(bytes) does not compile
//   TAKES_PIXEL_INPUT           marks a function that takes a pixel stage's input struct: inlined for WGSL, where Slang
//                               would otherwise copy the struct with its flat varyings still marked and no location
#pragma once

#ifdef ADAMANTIUM_WGSL

#ifdef ADAMANTIUM_COMPUTE

[[vk::binding(0, 1)]] RWStructuredBuffer<Atomic<uint>> DeviceMemory;

T LoadFromMemory<T>(uint address)
{
    uint words[sizeof(T) / 4];
    [ForceUnroll]
    for (uint i = 0; i < sizeof(T) / 4; i++)
    {
        words[i] = DeviceMemory[address / 4 + i].load();
    }

    return reinterpret<T>(words);
}

void StoreToMemory<T>(uint address, T value)
{
    uint words[sizeof(T) / 4] = reinterpret<uint[sizeof(T) / 4]>(value);
    [ForceUnroll]
    for (uint i = 0; i < sizeof(T) / 4; i++)
    {
        DeviceMemory[address / 4 + i].store(words[i]);
    }
}

uint AddInMemory(uint address, uint value)
{
    return DeviceMemory[address / 4].add(value);
}

#else

[[vk::binding(0, 1)]] ByteAddressBuffer DeviceMemory;

T LoadFromMemory<T>(uint address)
{
    return DeviceMemory.Load<T>(address);
}

// The compute shaders of an effect are read through, not compiled, with its others: there nothing is written.
void StoreToMemory<T>(uint address, T value)
{
}

uint AddInMemory(uint address, uint value)
{
    return 0;
}

#endif

struct Pointer<T>
{
    uint2 Address;

    __init(uint2 address)
    {
        Address = address;
    }

    __subscript(uint index) -> T
    {
        get { return LoadFromMemory<T>(Address.x + index * sizeof(T)); }
        [nonmutating] set { StoreToMemory<T>(Address.x + index * sizeof(T), newValue); }
    }

    __subscript(int index) -> T
    {
        get { return LoadFromMemory<T>(Address.x + uint(index) * sizeof(T)); }
        [nonmutating] set { StoreToMemory<T>(Address.x + uint(index) * sizeof(T), newValue); }
    }
};

Pointer<T> operator+<T>(Pointer<T> pointer, uint count)
{
    return Pointer<T>(uint2(pointer.Address.x + count * sizeof(T), 0u));
}

Pointer<T> operator+<T>(Pointer<T> pointer, int count)
{
    return Pointer<T>(uint2(pointer.Address.x + uint(count) * sizeof(T), 0u));
}

struct ColorBytes
{
    uint Bytes;
};

float4 ColorOfBytes(ColorBytes color)
{
    uint bytes = color.Bytes;
    return float4(bytes & 0xffu, (bytes >> 8) & 0xffu, (bytes >> 16) & 0xffu, bytes >> 24);
}

#define POINTER(T) Pointer<T>
#define POINTER_PARAMETER(T, Name) uint2 Name##Address; property Pointer<T> Name { get { return Pointer<T>(Name##Address); } }
#define ATOMIC_ADD(pointer, index, value, before) before = AddInMemory((pointer).Address.x + (index) * 4, value)
#define COLOR_BYTES ColorBytes
#define COLOR_OF(bytes) ColorOfBytes(bytes)
#define TAKES_PIXEL_INPUT [ForceInline]

#else

#define POINTER(T) T*
#define POINTER_PARAMETER(T, Name) T* Name
#define ATOMIC_ADD(pointer, index, value, before) InterlockedAdd(pointer[index], value, before)
#define COLOR_BYTES uint8_t4
#define COLOR_OF(bytes) float4(bytes)
#define TAKES_PIXEL_INPUT

#endif
