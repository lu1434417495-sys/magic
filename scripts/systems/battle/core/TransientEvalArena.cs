using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;

internal sealed class TransientEvalArena : IDisposable
{
    private readonly List<int[]> _rentedInts = new();
    private readonly List<short[]> _rentedShorts = new();
    private readonly List<ushort[]> _rentedUShorts = new();
    private readonly List<ulong[]> _rentedUlongs = new();
    private readonly List<byte[]> _rentedBytes = new();
    private bool _disposed;

    public int ActiveRentalCount =>
        _rentedInts.Count
        + _rentedShorts.Count
        + _rentedUShorts.Count
        + _rentedUlongs.Count
        + _rentedBytes.Count;

    public bool IsDisposed => _disposed;

    public int[] RentIntArray(int minLength, bool clear = false)
    {
        ThrowIfDisposed();
        ValidateMinLength(minLength);
        if (minLength == 0)
            return Array.Empty<int>();

        int[] buffer = ArrayPool<int>.Shared.Rent(minLength);
        if (clear)
            Array.Clear(buffer, 0, minLength);
        _rentedInts.Add(buffer);
        return buffer;
    }

    public short[] RentShortArray(int minLength, bool clear = false)
    {
        ThrowIfDisposed();
        ValidateMinLength(minLength);
        if (minLength == 0)
            return Array.Empty<short>();

        short[] buffer = ArrayPool<short>.Shared.Rent(minLength);
        if (clear)
            Array.Clear(buffer, 0, minLength);
        _rentedShorts.Add(buffer);
        return buffer;
    }

    public ushort[] RentUShortArray(int minLength, bool clear = false)
    {
        ThrowIfDisposed();
        ValidateMinLength(minLength);
        if (minLength == 0)
            return Array.Empty<ushort>();

        ushort[] buffer = ArrayPool<ushort>.Shared.Rent(minLength);
        if (clear)
            Array.Clear(buffer, 0, minLength);
        _rentedUShorts.Add(buffer);
        return buffer;
    }

    public ulong[] RentUlongArray(int minLength, bool clear = false)
    {
        ThrowIfDisposed();
        ValidateMinLength(minLength);
        if (minLength == 0)
            return Array.Empty<ulong>();

        ulong[] buffer = ArrayPool<ulong>.Shared.Rent(minLength);
        if (clear)
            Array.Clear(buffer, 0, minLength);
        _rentedUlongs.Add(buffer);
        return buffer;
    }

    public byte[] RentByteArray(int minLength, bool clear = false)
    {
        ThrowIfDisposed();
        ValidateMinLength(minLength);
        if (minLength == 0)
            return Array.Empty<byte>();

        byte[] buffer = ArrayPool<byte>.Shared.Rent(minLength);
        if (clear)
            Array.Clear(buffer, 0, minLength);
        _rentedBytes.Add(buffer);
        return buffer;
    }

    public DynamicBitPlane RentBitPlane(int bitCapacity)
    {
        ThrowIfDisposed();
        int wordCount = DynamicBitPlane.ComputeWordCount(bitCapacity);
        if (wordCount == 0)
            return DynamicBitPlane.WrapExisting(Array.Empty<ulong>(), 0);

        ulong[] buffer = RentUlongArray(wordCount, clear: true);
        return DynamicBitPlane.WrapExisting(buffer, bitCapacity);
    }

    public void ReturnAll()
    {
        ReturnList(_rentedInts, ArrayPool<int>.Shared);
        ReturnList(_rentedShorts, ArrayPool<short>.Shared);
        ReturnList(_rentedUShorts, ArrayPool<ushort>.Shared);
        ReturnList(_rentedUlongs, ArrayPool<ulong>.Shared);
        ReturnList(_rentedBytes, ArrayPool<byte>.Shared);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        ReturnAll();
    }

    private static void ReturnList<T>(List<T[]> rented, ArrayPool<T> pool)
    {
        int count = rented.Count;
        if (count == 0)
            return;

        for (int i = count - 1; i >= 0; i--)
        {
            T[] buffer = rented[i];
            rented.RemoveAt(i);
            if (buffer != null)
                pool.Return(buffer, clearArray: false);
        }
    }

    private static void ValidateMinLength(int minLength)
    {
        if (minLength < 0)
            throw new ArgumentOutOfRangeException(nameof(minLength), minLength, "Minimum array length must be non-negative.");
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(TransientEvalArena));
    }
}

internal sealed class ReusableStampArray : IDisposable
{
    private int[] _stamps;
    private int _capacity;
    private int _currentStamp = 1;
    private bool _disposed;

    public ReusableStampArray(int initialCapacity = 0)
    {
        if (initialCapacity < 0)
            throw new ArgumentOutOfRangeException(nameof(initialCapacity), initialCapacity, "Initial capacity must be non-negative.");

        if (initialCapacity > 0)
            EnsureCapacity(initialCapacity);
    }

    public int Capacity => _capacity;

    public int CurrentStamp => _currentStamp;

    public bool IsDisposed => _disposed;

    public void EnsureCapacity(int size)
    {
        ThrowIfDisposed();
        if (size < 0)
            throw new ArgumentOutOfRangeException(nameof(size), size, "Capacity must be non-negative.");
        if (size <= _capacity)
            return;

        if (_stamps != null && size <= _stamps.Length)
        {
            Array.Clear(_stamps, _capacity, size - _capacity);
            _capacity = size;
            return;
        }

        int[] next = ArrayPool<int>.Shared.Rent(size);
        if (_stamps != null && _capacity > 0)
            Array.Copy(_stamps, 0, next, 0, _capacity);
        Array.Clear(next, _capacity, size - _capacity);

        int[] previous = _stamps;
        _stamps = next;
        _capacity = size;
        if (previous != null)
            ArrayPool<int>.Shared.Return(previous, clearArray: false);
    }

    public void NextStamp()
    {
        ThrowIfDisposed();
        if (_currentStamp == int.MaxValue)
        {
            if (_stamps != null && _capacity > 0)
                Array.Clear(_stamps, 0, _capacity);
            _currentStamp = 1;
            return;
        }

        _currentStamp++;
    }

    internal void SetStampForTesting(int stamp)
    {
        ThrowIfDisposed();
        if (stamp <= 0)
            throw new ArgumentOutOfRangeException(nameof(stamp), stamp, "Stamp must be positive.");
        _currentStamp = stamp;
    }

    public void Mark(int index)
    {
        ThrowIfDisposed();
        ValidateIndex(index);
        _stamps[index] = _currentStamp;
    }

    public void Unmark(int index)
    {
        ThrowIfDisposed();
        ValidateIndex(index);
        _stamps[index] = 0;
    }

    public bool IsMarked(int index)
    {
        ThrowIfDisposed();
        ValidateIndex(index);
        return _stamps[index] == _currentStamp;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        int[] stamps = _stamps;
        _stamps = null;
        _capacity = 0;
        if (stamps != null)
            ArrayPool<int>.Shared.Return(stamps, clearArray: false);
    }

    private void ValidateIndex(int index)
    {
        if ((uint)index >= (uint)_capacity)
            throw new ArgumentOutOfRangeException(nameof(index), index, $"Stamp index must be in [0, {_capacity}).");
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(ReusableStampArray));
    }
}

internal sealed class RadixBucketQueue : IDisposable
{
    private int[] _bucketHeads;
    private int _bucketCount;
    private int _bucketMask;

    private int[] _nodes;
    private int[] _costs;
    private int[] _next;
    private int _entryCapacity;
    private int _entryCount;
    private int _freeHead = -1;

    private int _count;
    private int _currentCost;
    private int _maxQueuedCost;
    private bool _disposed;

    public RadixBucketQueue(int maxStepCost = 64, int initialEntryCapacity = 64)
    {
        if (maxStepCost < 0)
            throw new ArgumentOutOfRangeException(nameof(maxStepCost), maxStepCost, "Max step cost must be non-negative.");
        if (initialEntryCapacity < 0)
            throw new ArgumentOutOfRangeException(nameof(initialEntryCapacity), initialEntryCapacity, "Initial entry capacity must be non-negative.");

        int requiredBuckets = Math.Max(2, maxStepCost + 1);
        _bucketCount = NextPowerOfTwo(requiredBuckets);
        _bucketMask = _bucketCount - 1;
        _bucketHeads = ArrayPool<int>.Shared.Rent(_bucketCount);
        Array.Fill(_bucketHeads, -1, 0, _bucketCount);

        int entryCap = Math.Max(16, initialEntryCapacity);
        _nodes = ArrayPool<int>.Shared.Rent(entryCap);
        _costs = ArrayPool<int>.Shared.Rent(entryCap);
        _next = ArrayPool<int>.Shared.Rent(entryCap);
        _entryCapacity = Math.Min(_nodes.Length, Math.Min(_costs.Length, _next.Length));
    }

    public int Count => _count;

    public bool IsEmpty => _count == 0;

    public int BucketCount => _bucketCount;

    public bool IsDisposed => _disposed;

    public void Push(int node, int cost)
    {
        ThrowIfDisposed();
        if (cost < 0)
            throw new ArgumentOutOfRangeException(nameof(cost), cost, "Cost must be non-negative.");

        if (_count == 0)
        {
            _currentCost = cost;
            _maxQueuedCost = cost;
        }
        else
        {
            int newMin = cost < _currentCost ? cost : _currentCost;
            int newMax = cost > _maxQueuedCost ? cost : _maxQueuedCost;
            long requiredBuckets = ((long)newMax - newMin) + 1L;
            if (requiredBuckets > _bucketCount)
                GrowBuckets(requiredBuckets);

            _currentCost = newMin;
            _maxQueuedCost = newMax;
        }

        int entryIndex;
        if (_freeHead != -1)
        {
            entryIndex = _freeHead;
            _freeHead = _next[entryIndex];
        }
        else
        {
            if (_entryCount >= _entryCapacity)
                GrowEntries();
            entryIndex = _entryCount++;
        }

        int slot = cost & _bucketMask;
        _nodes[entryIndex] = node;
        _costs[entryIndex] = cost;
        _next[entryIndex] = _bucketHeads[slot];
        _bucketHeads[slot] = entryIndex;
        _count++;
    }

    public bool TryPop(out int node, out int cost)
    {
        ThrowIfDisposed();
        if (_count == 0)
        {
            node = 0;
            cost = 0;
            return false;
        }

        int slot = _currentCost & _bucketMask;
        while (_bucketHeads[slot] == -1)
        {
            _currentCost++;
            slot = _currentCost & _bucketMask;
        }

        int entryIndex = _bucketHeads[slot];
        _bucketHeads[slot] = _next[entryIndex];
        node = _nodes[entryIndex];
        cost = _costs[entryIndex];

        _next[entryIndex] = _freeHead;
        _freeHead = entryIndex;
        _count--;
        if (_count == 0)
        {
            _entryCount = 0;
            _freeHead = -1;
        }

        return true;
    }

    public void Clear()
    {
        ThrowIfDisposed();
        if (_count > 0 || _entryCount > 0)
        {
            Array.Fill(_bucketHeads, -1, 0, _bucketCount);
            _count = 0;
            _entryCount = 0;
            _freeHead = -1;
            _currentCost = 0;
            _maxQueuedCost = 0;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        ReturnArray(ref _bucketHeads);
        ReturnArray(ref _nodes);
        ReturnArray(ref _costs);
        ReturnArray(ref _next);
        _bucketCount = 0;
        _bucketMask = 0;
        _entryCapacity = 0;
        _entryCount = 0;
        _freeHead = -1;
        _count = 0;
    }

    private void GrowBuckets(long requiredBuckets)
    {
        if (requiredBuckets > int.MaxValue / 2)
            throw new InvalidOperationException($"RadixBucketQueue cost spread {requiredBuckets} exceeds supported ring size.");

        int newBucketCount = NextPowerOfTwo((int)requiredBuckets);
        int newMask = newBucketCount - 1;
        int[] newHeads = ArrayPool<int>.Shared.Rent(newBucketCount);
        Array.Fill(newHeads, -1, 0, newBucketCount);

        for (int i = 0; i < _bucketCount; i++)
        {
            int entry = _bucketHeads[i];
            while (entry != -1)
            {
                int next = _next[entry];
                int newSlot = _costs[entry] & newMask;
                _next[entry] = newHeads[newSlot];
                newHeads[newSlot] = entry;
                entry = next;
            }
        }

        ArrayPool<int>.Shared.Return(_bucketHeads, clearArray: false);
        _bucketHeads = newHeads;
        _bucketCount = newBucketCount;
        _bucketMask = newMask;
    }

    private void GrowEntries()
    {
        int newMinCapacity = checked(_entryCapacity * 2);
        int[] nextNodes = ArrayPool<int>.Shared.Rent(newMinCapacity);
        int[] nextCosts = ArrayPool<int>.Shared.Rent(newMinCapacity);
        int[] nextLinks = ArrayPool<int>.Shared.Rent(newMinCapacity);

        Array.Copy(_nodes, 0, nextNodes, 0, _entryCount);
        Array.Copy(_costs, 0, nextCosts, 0, _entryCount);
        Array.Copy(_next, 0, nextLinks, 0, _entryCount);

        ArrayPool<int>.Shared.Return(_nodes, clearArray: false);
        ArrayPool<int>.Shared.Return(_costs, clearArray: false);
        ArrayPool<int>.Shared.Return(_next, clearArray: false);

        _nodes = nextNodes;
        _costs = nextCosts;
        _next = nextLinks;
        _entryCapacity = Math.Min(_nodes.Length, Math.Min(_costs.Length, _next.Length));
    }

    private static int NextPowerOfTwo(int value)
    {
        if (value <= 2)
            return 2;
        uint rounded = BitOperations.RoundUpToPowerOf2((uint)value);
        return (int)rounded;
    }

    private static void ReturnArray(ref int[] array)
    {
        int[] local = array;
        array = null;
        if (local != null)
            ArrayPool<int>.Shared.Return(local, clearArray: false);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(RadixBucketQueue));
    }
}
