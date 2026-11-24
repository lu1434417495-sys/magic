using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

/// <summary>
/// Immutable typed container for specialized equipment-ability profile lists on an
/// <see cref="EquipmentAbilityBindingDefinition"/>. Keeps the core binding definition free of
/// per-set horizontal property bloat while preserving O(1) typed lookup and zero allocation for
/// unused profile categories.
/// </summary>
public sealed class EquipmentAbilityBindingProfileSet
{
    public static EquipmentAbilityBindingProfileSet Empty { get; } =
        new(new Dictionary<Type, object>());

    private readonly IReadOnlyDictionary<Type, object> _entries;

    private EquipmentAbilityBindingProfileSet(IReadOnlyDictionary<Type, object> entries)
    {
        _entries = entries;
    }

    public bool IsEmpty => _entries.Count == 0;

    public IReadOnlyList<T> Get<T>()
        where T : class
    {
        return _entries.TryGetValue(typeof(T), out object value)
            ? (IReadOnlyList<T>)value
            : Array.Empty<T>();
    }

    public bool Has<T>()
        where T : class =>
        _entries.TryGetValue(typeof(T), out object value) && ((IReadOnlyList<T>)value).Count > 0;

    public static EquipmentAbilityBindingProfileSet Of<T>(IReadOnlyList<T> items)
        where T : class
    {
        if (items == null || items.Count == 0)
            return Empty;
        return new EquipmentAbilityBindingProfileSet(
            new Dictionary<Type, object> { [typeof(T)] = NormalizeList(items) }
        );
    }

    public static EquipmentAbilityBindingProfileSet Of<T>(params T[] items)
        where T : class => Of((IReadOnlyList<T>)items);

    public EquipmentAbilityBindingProfileSet With<T>(IReadOnlyList<T> items)
        where T : class
    {
        var copy = new Dictionary<Type, object>(_entries);
        if (items == null || items.Count == 0)
            copy.Remove(typeof(T));
        else
            copy[typeof(T)] = NormalizeList(items);
        return copy.Count == 0 ? Empty : new EquipmentAbilityBindingProfileSet(copy);
    }

    public EquipmentAbilityBindingProfileSet With<T>(params T[] items)
        where T : class => With((IReadOnlyList<T>)items);

    public sealed class Builder
    {
        private Dictionary<Type, object> _entries;

        public Builder Add<T>(IReadOnlyList<T> items)
            where T : class
        {
            if (items == null || items.Count == 0)
                return this;
            _entries ??= new Dictionary<Type, object>();
            _entries[typeof(T)] = NormalizeList(items);
            return this;
        }

        public Builder Add<T>(params T[] items)
            where T : class => Add((IReadOnlyList<T>)items);

        public EquipmentAbilityBindingProfileSet Build() =>
            _entries == null || _entries.Count == 0
                ? Empty
                : new EquipmentAbilityBindingProfileSet(_entries);
    }

    private static IReadOnlyList<T> NormalizeList<T>(IReadOnlyList<T> items)
        where T : class
    {
        if (items is ReadOnlyCollection<T>)
            return items;
        var copy = new List<T>(items.Count);
        for (int i = 0; i < items.Count; i++)
            copy.Add(items[i]);
        return copy.AsReadOnly();
    }
}
