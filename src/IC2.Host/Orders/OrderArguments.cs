using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace IC2.Host.Orders;

public sealed class OrderArguments
{
    internal const int Limit = 1_000_000;

    private static readonly Regex IdPattern = new(@"\A[a-z0-9][a-z0-9_-]{0,63}\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex UnitStepPattern = new(@"\A[ab][0-9]{1,6}:[ab]\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly JsonObject? _arguments;
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly HashSet<string> _consumed = new(StringComparer.Ordinal);

    public OrderArguments(string verb, JsonObject? arguments)
    {
        Verb = verb;
        _arguments = arguments;
        if (arguments is null)
        {
            return;
        }

        foreach (var name in arguments.Select(pair => pair.Key))
        {
            if (!_names.Add(name))
            {
                Error ??= $"'{name}' is given more than once.";
            }
        }
    }

    public string Verb { get; }

    public string? Error { get; private set; }

    public string Id(string name)
    {
        var text = Text(name);
        if (text is null)
        {
            return string.Empty;
        }

        if (!IdPattern.IsMatch(text))
        {
            Error ??= $"'{name}' must be an id: 1 to 64 lower-case letters, digits, '_' or '-'.";
            return string.Empty;
        }

        return text;
    }

    public string? OptionalId(string name)
    {
        if (IsMissing(name))
        {
            return null;
        }

        var id = Id(name);
        return id.Length == 0 ? null : id;
    }

    public int Number(string name, bool nonNegative = true) =>
        NumberOrNull(name, nonNegative, required: true) ?? 0;

    public int? OptionalNumber(string name, bool nonNegative = true) =>
        NumberOrNull(name, nonNegative, required: false);

    public string? Indexes(string name, int minimum, bool spaced = false)
    {
        _consumed.Add(name);
        if (_arguments is null || !_arguments.TryGetPropertyValue(name, out var node) || node is not JsonArray array)
        {
            Error ??= $"'{name}' must be a list of whole numbers.";
            return null;
        }

        var values = new List<int>(array.Count);
        foreach (var item in array)
        {
            var number = WholeNumber(item);
            if (number is null || number < 0 || number > Limit)
            {
                Error ??= $"'{name}' must be a list of whole numbers from 0 to {Limit}.";
                return null;
            }

            values.Add(number.Value);
        }

        if (values.Count < minimum)
        {
            Error ??= $"'{name}' needs at least {minimum} number(s).";
            return null;
        }

        return string.Join(spaced ? " " : ",", values.Select(value => value.ToString(CultureInfo.InvariantCulture)));
    }

    public string? OptionalIndexes(string name)
    {
        if (IsMissing(name))
        {
            return null;
        }

        return Indexes(name, 1);
    }

    public string? UnitSteps(string name)
    {
        if (IsMissing(name))
        {
            return null;
        }

        _consumed.Add(name);
        if (_arguments is null || !_arguments.TryGetPropertyValue(name, out var node) || node is not JsonArray array || array.Count == 0)
        {
            Error ??= $"'{name}' must be a list of unit steps such as \"a0:b\".";
            return null;
        }

        var steps = new List<string>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonValue value || !value.TryGetValue(out string? text) || !UnitStepPattern.IsMatch(text))
            {
                Error ??= $"'{name}' must be a list of unit steps such as \"a0:b\".";
                return null;
            }

            steps.Add(text);
        }

        return string.Join(',', steps);
    }

    public string FreeText(string name, int maximumLength)
    {
        var text = Text(name);
        if (text is null)
        {
            return string.Empty;
        }

        if (text.Length == 0 || text.Length > maximumLength || text != text.Trim() || text.Contains("  ", StringComparison.Ordinal)
            || text.Any(c => c < ' ' || c > '~'))
        {
            Error ??= $"'{name}' must be 1 to {maximumLength} printable characters, with no leading or trailing space.";
            return string.Empty;
        }

        return text;
    }

    public bool Has(string name) => _arguments is not null && _arguments.ContainsKey(name);

    public void Finish()
    {
        foreach (var name in _names.Where(name => !_consumed.Contains(name)))
        {
            Error ??= $"'{name}' is not an argument of '{Verb}'.";
        }
    }

    private string? Text(string name)
    {
        _consumed.Add(name);
        if (_arguments is null || !_arguments.TryGetPropertyValue(name, out var node) || node is not JsonValue value
            || !value.TryGetValue(out string? text))
        {
            Error ??= $"'{name}' is missing or not text.";
            return null;
        }

        return text;
    }

    private int? NumberOrNull(string name, bool nonNegative, bool required)
    {
        if (!required && IsMissing(name))
        {
            return null;
        }

        _consumed.Add(name);
        if (_arguments is null || !_arguments.TryGetPropertyValue(name, out var node))
        {
            Error ??= $"'{name}' is missing.";
            return null;
        }

        var number = WholeNumber(node);
        if (number is null)
        {
            Error ??= $"'{name}' must be a whole number.";
            return null;
        }

        if (number < -Limit || number > Limit || (nonNegative && number < 0))
        {
            Error ??= $"'{name}' must be between {(nonNegative ? 0 : -Limit)} and {Limit}.";
            return null;
        }

        return number;
    }

    private static int? WholeNumber(JsonNode? node)
    {
        if (node is not JsonValue value)
        {
            return null;
        }

        if (value.TryGetValue(out int number))
        {
            return number;
        }

        if (value.TryGetValue(out string? text)
            && int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private bool IsMissing(string name) => _arguments is null || !_arguments.ContainsKey(name);

}
