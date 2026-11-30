using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Godot;

// The signature is process-local. Fixed field order, type tags and length prefixes
// make the stream unambiguous without a temporary string or object graph.
internal sealed class BattlePreviewSignatureWriter : IDisposable
{
    private enum Token : byte { Null, False, True, Integer, Unsigned, Real, Decimal, Text, Coord, Map, Sequence, End }

    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly byte[] _buffer = ArrayPool<byte>.Shared.Rent(1024);
    private readonly Dictionary<StringName, string> _nameTexts;
    private int _length;

    internal BattlePreviewSignatureWriter(Dictionary<StringName, string> nameTexts = null) =>
        _nameTexts = nameTexts;

    internal UInt128 Finish()
    {
        Flush();
        Span<byte> digest = stackalloc byte[32];
        _hash.GetHashAndReset(digest);
        return BinaryPrimitives.ReadUInt128LittleEndian(digest);
    }

    public void Dispose()
    {
        _hash.Dispose();
        ArrayPool<byte>.Shared.Return(_buffer);
    }

    internal void AppendNull() => Tag(Token.Null);
    internal void Append(bool value) => Tag(value ? Token.True : Token.False);
    internal void Append(int value) => Append((long)value);
    internal void Append(long value)
    {
        Tag(Token.Integer);
        WriteInt64(value);
    }

    internal void Append(double value)
    {
        Tag(Token.Real);
        WriteInt64(BitConverter.DoubleToInt64Bits(value));
    }

    internal void Append(Vector2I value)
    {
        Tag(Token.Coord);
        WriteInt32(value.X);
        WriteInt32(value.Y);
    }

    internal void Append(string value)
    {
        if (value == null)
        {
            AppendNull();
            return;
        }
        Tag(Token.Text);
        WriteInt32(value.Length);
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(value.AsSpan());
        if (bytes.Length > _buffer.Length - _length)
        {
            Flush();
            if (bytes.Length > _buffer.Length)
            {
                _hash.AppendData(bytes);
                return;
            }
        }
        bytes.CopyTo(_buffer.AsSpan(_length));
        _length += bytes.Length;
    }

    internal void Append(StringName value) => Append(GetNameText(value));

    internal string GetNameText(StringName value)
    {
        if (value?.IsEmpty != false)
            return "";
        if (_nameTexts == null)
            return value.ToString();
        if (!_nameTexts.TryGetValue(value, out string text))
        {
            text = value.ToString();
            _nameTexts.Add(value, text);
        }
        return text;
    }

    internal void BeginSequence() => Tag(Token.Sequence);
    internal void EndSequence() => Tag(Token.End);
    internal void BeginMap() => Tag(Token.Map);
    internal void EndMap() => Tag(Token.End);

    internal void AppendNames(IEnumerable<StringName> values)
    {
        BeginSequence();
        if (values != null)
            foreach (StringName value in values)
                Append(value);
        EndSequence();
    }

    internal void AppendNameMap<T>(IEnumerable<KeyValuePair<StringName, T>> values,
        Action<BattlePreviewSignatureWriter, T> appendValue) =>
        AppendNameMap(values?.GetEnumerator(), appendValue);

    internal void AppendNameMap<T>(Dictionary<StringName, T>.Enumerator values,
        Action<BattlePreviewSignatureWriter, T> appendValue,
        Func<KeyValuePair<StringName, T>, bool> include = null)
    {
        BeginMap();
        using var entries = new SortedEntries<T>();
        while (values.MoveNext())
        {
            var entry = values.Current;
            if (include == null || include(entry))
                entries.Add(GetNameText(entry.Key), entry.Value);
        }
        entries.AppendTo(this, appendValue);
        EndMap();
    }

    private void AppendNameMap<T>(IEnumerator<KeyValuePair<StringName, T>> values,
        Action<BattlePreviewSignatureWriter, T> appendValue)
    {
        BeginMap();
        using (values)
        {
            using var entries = new SortedEntries<T>();
            while (values?.MoveNext() == true)
                entries.Add(GetNameText(values.Current.Key), values.Current.Value);
            entries.AppendTo(this, appendValue);
        }
        EndMap();
    }

    // Some component owners expose their continuation state only as a plain value.
    // Stream those smaller projections using the same map and sequence boundaries.
    internal void AppendValue(object value)
    {
        switch (value)
        {
            case null: AppendNull(); break;
            case bool flag: Append(flag); break;
            case byte or sbyte or short or ushort or int or uint or long: Append(Convert.ToInt64(value)); break;
            case ulong wide:
                if (wide <= long.MaxValue) Append((long)wide);
                else
                {
                    Tag(Token.Unsigned);
                    WriteInt64(unchecked((long)wide));
                }
                break;
            case float single: Append((double)single); break;
            case double real: Append(real); break;
            case decimal exact:
                Tag(Token.Decimal);
                Span<int> bits = stackalloc int[4];
                decimal.GetBits(exact, bits);
                foreach (int bit in bits) WriteInt32(bit);
                break;
            case StringName name: Append(name); break;
            case string text: Append(text); break;
            case Vector2I coord: Append(coord); break;
            case IReadOnlyDictionary<string, object> map:
                Tag(Token.Map);
                using (var entries = new SortedEntries<object>())
                {
                    foreach (var entry in map) entries.Add(entry.Key, entry.Value);
                    entries.AppendTo(this, static (writer, value) => writer.AppendValue(value));
                }
                Tag(Token.End);
                break;
            case IDictionary map:
                Tag(Token.Map);
                using (var entries = new SortedEntries<object>())
                {
                    foreach (DictionaryEntry entry in map)
                        entries.Add(entry.Key is StringName key ? GetNameText(key) : entry.Key?.ToString() ?? "", entry.Value);
                    entries.AppendTo(this, static (writer, value) => writer.AppendValue(value));
                }
                Tag(Token.End);
                break;
            case IEnumerable sequence:
                BeginSequence();
                foreach (object item in sequence) AppendValue(item);
                EndSequence();
                break;
            default: Append(value.ToString()); break;
        }
    }

    private void Tag(Token token)
    {
        if (_length == _buffer.Length) Flush();
        _buffer[_length++] = (byte)token;
    }

    private void WriteInt32(int value)
    {
        if (_length > _buffer.Length - sizeof(int)) Flush();
        BinaryPrimitives.WriteInt32LittleEndian(_buffer.AsSpan(_length), value);
        _length += sizeof(int);
    }

    private void WriteInt64(long value)
    {
        if (_length > _buffer.Length - sizeof(long)) Flush();
        BinaryPrimitives.WriteInt64LittleEndian(_buffer.AsSpan(_length), value);
        _length += sizeof(long);
    }

    private void Flush()
    {
        _hash.AppendData(_buffer.AsSpan(0, _length));
        _length = 0;
    }

    private sealed class KeyComparer<T> : IComparer<KeyValuePair<string, T>>
    {
        internal static readonly KeyComparer<T> Instance = new();
        public int Compare(KeyValuePair<string, T> left, KeyValuePair<string, T> right) =>
            string.CompareOrdinal(left.Key, right.Key);
    }

    private struct SortedEntries<T> : IDisposable
    {
        private KeyValuePair<string, T>[] _entries;
        private int _count;

        internal void Add(string key, T value)
        {
            if (_entries == null)
                _entries = ArrayPool<KeyValuePair<string, T>>.Shared.Rent(4);
            else if (_count == _entries.Length)
            {
                var grown = ArrayPool<KeyValuePair<string, T>>.Shared.Rent(_count * 2);
                Array.Copy(_entries, grown, _count);
                Dispose();
                _entries = grown;
            }
            _entries[_count++] = new(key, value);
        }

        internal readonly void AppendTo(BattlePreviewSignatureWriter writer,
            Action<BattlePreviewSignatureWriter, T> appendValue)
        {
            if (_count == 0) return;
            if (_count > 1) Array.Sort(_entries, 0, _count, KeyComparer<T>.Instance);
            for (int index = 0; index < _count; index++)
            {
                writer.Append(_entries[index].Key);
                appendValue(writer, _entries[index].Value);
            }
        }

        public readonly void Dispose()
        {
            if (_entries != null)
                ArrayPool<KeyValuePair<string, T>>.Shared.Return(_entries, clearArray: true);
        }
    }
}
