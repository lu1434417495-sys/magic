using System;
using System.Buffers;
using System.Numerics;

internal struct DynamicBitPlane : IDisposable
{
    private ulong[] _words;
    private int _bitCapacity;
    private int _wordCount;
    private bool _ownsBuffer;
    private bool _disposed;

    private DynamicBitPlane(ulong[] words, int bitCapacity, int wordCount, bool ownsBuffer)
    {
        _words = words;
        _bitCapacity = bitCapacity;
        _wordCount = wordCount;
        _ownsBuffer = ownsBuffer;
        _disposed = false;
    }

    public int BitCapacity => _bitCapacity;

    public int WordCount => _wordCount;

    public bool IsDisposed => _disposed;

    public bool IsOwned => _ownsBuffer;

    public ReadOnlySpan<ulong> WordsSpan
    {
        get
        {
            ThrowIfDisposed();
            return _wordCount == 0 || _words == null
                ? ReadOnlySpan<ulong>.Empty
                : _words.AsSpan(0, _wordCount);
        }
    }

    private ulong TailMask
    {
        get
        {
            if (_bitCapacity <= 0)
                return 0UL;
            int remainder = _bitCapacity & 63;
            return remainder == 0 ? ulong.MaxValue : (1UL << remainder) - 1UL;
        }
    }

    public static int ComputeWordCount(int bitCapacity)
    {
        if (bitCapacity < 0)
            throw new ArgumentOutOfRangeException(nameof(bitCapacity), bitCapacity, "BitCapacity must be non-negative.");
        return bitCapacity == 0 ? 0 : (bitCapacity + 63) >> 6;
    }

    public static int ToIndex(int x, int y, int width)
    {
        return (y * width) + x;
    }

    public static DynamicBitPlane Rent(int bitCapacity)
    {
        int wordCount = ComputeWordCount(bitCapacity);
        if (wordCount == 0)
            return new DynamicBitPlane(Array.Empty<ulong>(), 0, 0, ownsBuffer: false);

        ulong[] buffer = ArrayPool<ulong>.Shared.Rent(wordCount);
        Array.Clear(buffer, 0, wordCount);
        return new DynamicBitPlane(buffer, bitCapacity, wordCount, ownsBuffer: true);
    }

    public static DynamicBitPlane WrapExisting(ulong[] buffer, int bitCapacity)
    {
        int wordCount = ComputeWordCount(bitCapacity);
        if (wordCount == 0)
            return new DynamicBitPlane(buffer ?? Array.Empty<ulong>(), 0, 0, ownsBuffer: false);

        if (buffer == null)
            throw new ArgumentNullException(nameof(buffer));
        if (buffer.Length < wordCount)
            throw new ArgumentException(
                $"Buffer length {buffer.Length} is smaller than required word count {wordCount} for bit capacity {bitCapacity}.",
                nameof(buffer)
            );

        return new DynamicBitPlane(buffer, bitCapacity, wordCount, ownsBuffer: false);
    }

    public void Clear()
    {
        ThrowIfDisposed();
        if (_wordCount > 0)
            Array.Clear(_words, 0, _wordCount);
    }

    public void SetAll()
    {
        ThrowIfDisposed();
        if (_wordCount == 0)
            return;

        Array.Fill(_words, ulong.MaxValue, 0, _wordCount);
        _words[_wordCount - 1] = TailMask;
    }

    public void Set(int index)
    {
        ThrowIfDisposed();
        ValidateIndex(index);
        _words[index >> 6] |= 1UL << (index & 63);
    }

    public void ClearBit(int index)
    {
        ThrowIfDisposed();
        ValidateIndex(index);
        _words[index >> 6] &= ~(1UL << (index & 63));
    }

    public bool Test(int index)
    {
        ThrowIfDisposed();
        ValidateIndex(index);
        return (_words[index >> 6] & (1UL << (index & 63))) != 0UL;
    }

    public void Set(int x, int y, int width)
    {
        Set(ValidateAndToIndex(x, y, width));
    }

    public void ClearBit(int x, int y, int width)
    {
        ClearBit(ValidateAndToIndex(x, y, width));
    }

    public bool Test(int x, int y, int width)
    {
        return Test(ValidateAndToIndex(x, y, width));
    }

    public void CopyFrom(in DynamicBitPlane other)
    {
        ThrowIfDisposed();
        ValidateCompatible(in other);
        if (_wordCount == 0)
            return;

        Array.Copy(other._words, 0, _words, 0, _wordCount);
        _words[_wordCount - 1] &= TailMask;
    }

    public void Not()
    {
        ThrowIfDisposed();
        int wordCount = _wordCount;
        if (wordCount == 0)
            return;

        ulong[] dst = _words;
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            int simdWidth = Vector<ulong>.Count;
            int simdLimit = wordCount - simdWidth;
            for (; i <= simdLimit; i += simdWidth)
            {
                var va = new Vector<ulong>(dst, i);
                (~va).CopyTo(dst, i);
            }
        }

        for (; i < wordCount; i++)
            dst[i] = ~dst[i];

        dst[wordCount - 1] &= TailMask;
    }

    public void OrWith(in DynamicBitPlane other)
    {
        ThrowIfDisposed();
        ValidateCompatible(in other);
        int wordCount = _wordCount;
        if (wordCount == 0)
            return;

        ulong[] dst = _words;
        ulong[] src = other._words;
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            int simdWidth = Vector<ulong>.Count;
            int simdLimit = wordCount - simdWidth;
            for (; i <= simdLimit; i += simdWidth)
            {
                var va = new Vector<ulong>(dst, i);
                var vb = new Vector<ulong>(src, i);
                (va | vb).CopyTo(dst, i);
            }
        }

        for (; i < wordCount; i++)
            dst[i] |= src[i];

        dst[wordCount - 1] &= TailMask;
    }

    public void AndWith(in DynamicBitPlane other)
    {
        ThrowIfDisposed();
        ValidateCompatible(in other);
        int wordCount = _wordCount;
        if (wordCount == 0)
            return;

        ulong[] dst = _words;
        ulong[] src = other._words;
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            int simdWidth = Vector<ulong>.Count;
            int simdLimit = wordCount - simdWidth;
            for (; i <= simdLimit; i += simdWidth)
            {
                var va = new Vector<ulong>(dst, i);
                var vb = new Vector<ulong>(src, i);
                (va & vb).CopyTo(dst, i);
            }
        }

        for (; i < wordCount; i++)
            dst[i] &= src[i];

        dst[wordCount - 1] &= TailMask;
    }

    public void AndNotWith(in DynamicBitPlane other)
    {
        ThrowIfDisposed();
        ValidateCompatible(in other);
        int wordCount = _wordCount;
        if (wordCount == 0)
            return;

        ulong[] dst = _words;
        ulong[] src = other._words;
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            int simdWidth = Vector<ulong>.Count;
            int simdLimit = wordCount - simdWidth;
            for (; i <= simdLimit; i += simdWidth)
            {
                var va = new Vector<ulong>(dst, i);
                var vb = new Vector<ulong>(src, i);
                Vector.AndNot(va, vb).CopyTo(dst, i);
            }
        }

        for (; i < wordCount; i++)
            dst[i] &= ~src[i];

        dst[wordCount - 1] &= TailMask;
    }

    public int PopCount()
    {
        ThrowIfDisposed();
        int wordCount = _wordCount;
        if (wordCount == 0)
            return 0;

        ulong[] words = _words;
        int lastWordIndex = wordCount - 1;
        int total = 0;
        for (int i = 0; i < lastWordIndex; i++)
            total += BitOperations.PopCount(words[i]);

        total += BitOperations.PopCount(words[lastWordIndex] & TailMask);
        return total;
    }

    public bool Any()
    {
        ThrowIfDisposed();
        int wordCount = _wordCount;
        if (wordCount == 0)
            return false;

        ulong[] words = _words;
        int lastWordIndex = wordCount - 1;
        for (int i = 0; i < lastWordIndex; i++)
        {
            if (words[i] != 0UL)
                return true;
        }

        return (words[lastWordIndex] & TailMask) != 0UL;
    }

    public int CountIntersection(in DynamicBitPlane other)
    {
        ThrowIfDisposed();
        ValidateCompatible(in other);
        int wordCount = _wordCount;
        if (wordCount == 0)
            return 0;

        ulong[] a = _words;
        ulong[] b = other._words;
        int lastWordIndex = wordCount - 1;
        int total = 0;
        for (int i = 0; i < lastWordIndex; i++)
            total += BitOperations.PopCount(a[i] & b[i]);

        total += BitOperations.PopCount(a[lastWordIndex] & b[lastWordIndex] & TailMask);
        return total;
    }

    public int NextSetBit(int startIndex)
    {
        ThrowIfDisposed();
        if (startIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(startIndex), startIndex, "Start index must be non-negative.");
        if (startIndex >= _bitCapacity || _wordCount == 0)
            return -1;

        ulong[] words = _words;
        int lastWordIndex = _wordCount - 1;
        int wordIndex = startIndex >> 6;
        int bitOffset = startIndex & 63;

        ulong word = words[wordIndex];
        if (wordIndex == lastWordIndex)
            word &= TailMask;

        word &= ulong.MaxValue << bitOffset;
        if (word != 0UL)
            return (wordIndex << 6) + BitOperations.TrailingZeroCount(word);

        for (wordIndex++; wordIndex < _wordCount; wordIndex++)
        {
            word = words[wordIndex];
            if (wordIndex == lastWordIndex)
                word &= TailMask;

            if (word != 0UL)
                return (wordIndex << 6) + BitOperations.TrailingZeroCount(word);
        }

        return -1;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        ulong[] words = _words;
        _words = null;
        if (_ownsBuffer && words != null)
            ArrayPool<ulong>.Shared.Return(words, clearArray: false);
        _ownsBuffer = false;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(DynamicBitPlane));
    }

    private void ValidateIndex(int index)
    {
        if ((uint)index >= (uint)_bitCapacity)
            throw new ArgumentOutOfRangeException(nameof(index), index, $"Bit index must be in [0, {_bitCapacity}).");
    }

    private int ValidateAndToIndex(int x, int y, int width)
    {
        if (width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), width, "Grid width must be positive.");
        if ((uint)x >= (uint)width)
            throw new ArgumentOutOfRangeException(nameof(x), x, $"X coordinate must be in [0, {width}).");
        if (y < 0)
            throw new ArgumentOutOfRangeException(nameof(y), y, "Y coordinate must be non-negative.");

        long index = ((long)y * width) + x;
        if (index < 0 || index >= _bitCapacity)
            throw new ArgumentOutOfRangeException(nameof(y), y, $"Grid coordinate ({x}, {y}) exceeds bit capacity {_bitCapacity}.");

        return (int)index;
    }

    private void ValidateCompatible(in DynamicBitPlane other)
    {
        if (other._disposed)
            throw new ObjectDisposedException(nameof(other));
        if (_bitCapacity != other._bitCapacity)
            throw new ArgumentException(
                $"DynamicBitPlane capacity mismatch: {_bitCapacity} vs {other._bitCapacity}.",
                nameof(other)
            );
    }
}

internal struct DynamicBitPlaneGrid : IDisposable
{
    private DynamicBitPlane _plane;
    private readonly int _width;
    private readonly int _height;

    private DynamicBitPlaneGrid(DynamicBitPlane plane, int width, int height)
    {
        _plane = plane;
        _width = width;
        _height = height;
    }

    public int Width => _width;

    public int Height => _height;

    public int BitCapacity => _plane.BitCapacity;

    public bool IsDisposed => _plane.IsDisposed;

    public DynamicBitPlane Plane => _plane;

    public static DynamicBitPlaneGrid Rent(int width, int height)
    {
        ValidateDimensions(width, height);
        int cellCount = checked(width * height);
        return new DynamicBitPlaneGrid(DynamicBitPlane.Rent(cellCount), width, height);
    }

    public static DynamicBitPlaneGrid Wrap(DynamicBitPlane plane, int width, int height)
    {
        ValidateDimensions(width, height);
        int cellCount = checked(width * height);
        if (plane.BitCapacity != cellCount)
            throw new ArgumentException(
                $"Plane bit capacity {plane.BitCapacity} does not match grid size {width}x{height} ({cellCount}).",
                nameof(plane)
            );
        return new DynamicBitPlaneGrid(plane, width, height);
    }

    public bool InBounds(int x, int y)
    {
        return (uint)x < (uint)_width && (uint)y < (uint)_height;
    }

    public int ToIndex(int x, int y)
    {
        ValidateCoords(x, y);
        return (y * _width) + x;
    }

    public void Set(int x, int y)
    {
        _plane.Set(ToIndex(x, y));
    }

    public void ClearBit(int x, int y)
    {
        _plane.ClearBit(ToIndex(x, y));
    }

    public bool Test(int x, int y)
    {
        return _plane.Test(ToIndex(x, y));
    }

    public void Clear()
    {
        _plane.Clear();
    }

    public void SetAll()
    {
        _plane.SetAll();
    }

    public int PopCount()
    {
        return _plane.PopCount();
    }

    public bool Any()
    {
        return _plane.Any();
    }

    public void Dispose()
    {
        _plane.Dispose();
    }

    private static void ValidateDimensions(int width, int height)
    {
        if (width < 0)
            throw new ArgumentOutOfRangeException(nameof(width), width, "Grid width must be non-negative.");
        if (height < 0)
            throw new ArgumentOutOfRangeException(nameof(height), height, "Grid height must be non-negative.");
    }

    private void ValidateCoords(int x, int y)
    {
        if (!InBounds(x, y))
            throw new ArgumentOutOfRangeException($"({x}, {y}) is outside grid bounds {_width}x{_height}.");
    }
}
