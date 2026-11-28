using System.Collections;
using System.ComponentModel;

namespace ClusterJAM.Desktop.App.Infrastructure;

public abstract class ValidatableObservableObject : ObservableObject, INotifyDataErrorInfo
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    public bool HasErrors => _errors.Count > 0;

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public IEnumerable GetErrors(string? propertyName)
    {
        if (string.IsNullOrEmpty(propertyName))
        {
            return _errors.Values.SelectMany(messages => messages).ToArray();
        }
        return _errors.TryGetValue(propertyName, out var messages)
            ? messages.ToArray()
            : Array.Empty<string>();
    }

    public string GetFirstError(string propertyName) =>
        _errors.TryGetValue(propertyName, out var messages) && messages.Count > 0
            ? messages[0]
            : "";

    protected void SetError(string propertyName, string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            ClearErrors(propertyName);
            return;
        }
        SetErrors(propertyName, [message]);
    }

    protected void SetErrors(string propertyName, IEnumerable<string> messages)
    {
        var normalized = messages
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .Select(message => message.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (normalized.Count == 0)
        {
            ClearErrors(propertyName);
            return;
        }

        if (_errors.TryGetValue(propertyName, out var existing) && existing.SequenceEqual(normalized))
        {
            return;
        }

        _errors[propertyName] = normalized;
        OnErrorsChanged(propertyName);
    }

    protected void ClearErrors(string? propertyName = null)
    {
        if (propertyName is null)
        {
            if (_errors.Count == 0)
            {
                return;
            }
            var affected = _errors.Keys.ToArray();
            _errors.Clear();
            foreach (var name in affected)
            {
                ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(name));
            }
            OnPropertyChanged(nameof(HasErrors));
            return;
        }

        if (_errors.Remove(propertyName))
        {
            OnErrorsChanged(propertyName);
        }
    }

    protected IReadOnlyList<string> ApplyServerValidationErrors(
        IReadOnlyList<string> serverErrors,
        IReadOnlyDictionary<string, string> fieldMap,
        Func<string, string, string>? formatFieldError = null)
    {
        var grouped = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var unmatched = new List<string>();

        foreach (var raw in serverErrors)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }
            var entry = raw.Trim();
            var separator = entry.IndexOf(':');
            if (separator > 0)
            {
                var field = entry[..separator].Trim();
                var detail = entry[(separator + 1)..].Trim();
                if (TryResolveProperty(fieldMap, field, out var propertyName))
                {
                    var message = formatFieldError is not null
                        ? formatFieldError(field, detail)
                        : (string.IsNullOrWhiteSpace(detail) ? "Valor no válido." : detail);
                    if (!grouped.TryGetValue(propertyName, out var list))
                    {
                        list = [];
                        grouped[propertyName] = list;
                    }
                    list.Add(message);
                    continue;
                }
            }
            unmatched.Add(entry);
        }

        foreach (var pair in grouped)
        {
            SetErrors(pair.Key, pair.Value);
        }

        return unmatched;
    }

    private static bool TryResolveProperty(
        IReadOnlyDictionary<string, string> fieldMap,
        string apiField,
        out string propertyName)
    {
        if (fieldMap.TryGetValue(apiField, out propertyName!))
        {
            return true;
        }
        foreach (var pair in fieldMap)
        {
            if (string.Equals(pair.Key, apiField, StringComparison.OrdinalIgnoreCase))
            {
                propertyName = pair.Value;
                return true;
            }
        }
        propertyName = "";
        return false;
    }

    private void OnErrorsChanged(string propertyName)
    {
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName));
        OnPropertyChanged(nameof(HasErrors));
    }
}
