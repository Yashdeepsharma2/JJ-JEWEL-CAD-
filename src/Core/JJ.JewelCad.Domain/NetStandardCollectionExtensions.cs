namespace JJ.JewelCad.Domain;

/// <summary>Dictionary.TryAdd equivalent for the portable netstandard2.0 domain target.</summary>
public static class NetStandardCollectionExtensions
{
    public static bool Contains(this string value, string text, StringComparison comparison) =>
        value.IndexOf(text, comparison) >= 0;

    public static bool TryAdd<TKey, TValue>(this Dictionary<TKey, TValue> dictionary, TKey key, TValue value)
        where TKey : notnull
    {
        if (dictionary.ContainsKey(key)) { return false; }
        dictionary.Add(key, value);
        return true;
    }
}
