using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace LibrarySelfTest;

internal static unsafe class MemoryCalls
{
    public static void Run()
    {
        Results.Add("Marshal int", () =>
        {
            nint memory = Marshal.AllocHGlobal(8);
            Marshal.WriteInt32(memory, 4, 7);
            int value = Marshal.ReadInt32(memory, 4);
            Marshal.FreeHGlobal(memory);
            return value;
        });
        Results.Add("Marshal first byte of int", () =>
        {
            nint memory = Marshal.AllocHGlobal(4);
            Marshal.WriteInt32(memory, 7);
            byte value = Marshal.ReadByte(memory);
            Marshal.FreeHGlobal(memory);
            return value;
        });
        Results.Add("Marshal copy", () =>
        {
            var bytes = new byte[] { 1, 2, 3, 4 };
            nint memory = Marshal.AllocHGlobal(4);
            Marshal.Copy(bytes, 0, memory, 4);
            var copy = new byte[4];
            Marshal.Copy(memory, copy, 0, 4);
            Marshal.FreeHGlobal(memory);
            return Convert.ToHexString(copy);
        });
        Results.Add("NativeMemory alloc", () =>
        {
            int* memory = (int*)NativeMemory.AllocZeroed(4, sizeof(int));
            memory[2] = 5;
            int value = memory[2] + memory[3];
            NativeMemory.Free(memory);
            return value;
        });
        Results.Add("overlapped struct", () =>
        {
            var value = new Overlapped { Number = 1.5f, Late = 7 };
            return value.Bits + " " + value.Late + " " + sizeof(Overlapped);
        });
        Results.Add("packed struct", () =>
        {
            var value = new Packed(1, 2, 3);
            return sizeof(Packed) + " " + ((byte*)&value)[0] + " " + *(short*)((byte*)&value + 5);
        });
        Results.Add("pinned array", () =>
        {
            var numbers = new[] { 1, 2, 3 };
            fixed (int* first = numbers)
            return first[2];
        });
        Results.Add("GCHandle pinned", () =>
        {
            var numbers = new[] { 1, 2, 3 };
            GCHandle handle = GCHandle.Alloc(numbers, GCHandleType.Pinned);
            int value = ((int*)handle.AddrOfPinnedObject())[1];
            handle.Free();
            return value;
        });
        Results.Add("stackalloc", () =>
        {
            Span<int> numbers = stackalloc int[4];
            numbers.Fill(3);
            return numbers[0] + numbers[3];
        });
        Results.Add("struct through pointer", () =>
        {
            var sample = new Sample(1, 2, 3.5f);
            Sample* pointer = &sample;
            return pointer->Weight + pointer->Level;
        });
        Results.Add("MemoryMarshal cast to bytes",
            () => Convert.ToHexString(MemoryMarshal.AsBytes<int>(new[] { 1, 2 })));
        Results.Add("MemoryMarshal read struct", () =>
        {
            Span<byte> bytes = stackalloc byte[sizeof(Sample)];
            MemoryMarshal.Write(bytes, new Sample(4, 5, 6));
            return MemoryMarshal.Read<Sample>(bytes).Level;
        });
        Results.Add("BitConverter bytes", () => Convert.ToHexString(BitConverter.GetBytes(1)));
        Results.Add("BitConverter is little endian", () => BitConverter.IsLittleEndian);
        Results.Add("BitConverter float bits", () => BitConverter.SingleToInt32Bits(1.5f));
        Results.Add("BinaryPrimitives little", () =>
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, 258);
            return Convert.ToHexString(bytes);
        });
        Results.Add("BinaryPrimitives big", () =>
        {
            var bytes = new byte[8];
            BinaryPrimitives.WriteDoubleBigEndian(bytes, 1.5);
            return Convert.ToHexString(bytes);
        });
        Results.Add("Unsafe size and add", () =>
        {
            var numbers = new[] { 1, 2, 3 };
            return Unsafe.Add(ref numbers[0], 2) + Unsafe.SizeOf<Sample>();
        });
        Results.Add("Unsafe bit cast", () => Unsafe.BitCast<float, int>(2f));
        Results.Add("ArrayPool", () =>
        {
            byte[] rented = ArrayPool<byte>.Shared.Rent(100);
            ArrayPool<byte>.Shared.Return(rented);
            return rented.Length;
        });
        Results.Add("Memory slice", () => new Memory<int>(new[] { 1, 2, 3 }).Slice(1).Span[1]);
        Results.Add("CollectionsMarshal", () => CollectionsMarshal.AsSpan(new List<int> { 1, 2 })[1]);
        Results.Add("CollectionsMarshal value ref", () =>
        {
            var counts = new Dictionary<string, int>();
            CollectionsMarshal.GetValueRefOrAddDefault(counts, "a", out _) += 4;
            return counts["a"];
        });
        Results.Add("Buffer block copy", () =>
        {
            var bytes = new byte[8];
            Buffer.BlockCopy(new[] { 1, 2 }, 0, bytes, 0, 8);
            return Convert.ToHexString(bytes);
        });
        Results.Add("Span search",
            () => new ReadOnlySpan<byte>(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18 })
                .IndexOf((byte)18));
        Results.Add("Span sequence equal", () => new[] { 1, 2, 3 }.AsSpan().SequenceEqual(new[] { 1, 2, 3 }));
        Results.Add("Span reverse and sort", () =>
        {
            var numbers = new[] { 3, 1, 2 };
            numbers.AsSpan().Sort();
            numbers.AsSpan().Reverse();
            return string.Join(",", numbers);
        });
    }
}
