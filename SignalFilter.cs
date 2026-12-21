namespace VehicleViewer;

// Compile once per edit. Each OR branch contains required and excluded terms.
sealed class SignalFilter
{
    sealed class Term(string word)
    {
        readonly bool exclude = word.Length > 1 && word[0] == '-';
        readonly string[] parts = (word.Length > 1 && word[0] == '-' ? word[1..] : word)
            .Split('*', StringSplitOptions.RemoveEmptyEntries);

        bool Contains(string text)
        {
            int offset = 0;
            foreach (string part in parts)
            {
                int i = text.IndexOf(part, offset, StringComparison.OrdinalIgnoreCase);
                if (i < 0) return false;
                offset = i + part.Length;
            }
            return true;
        }

        public bool Matches(string name, string column, string description) =>
            exclude != (Contains(name) || Contains(column) || Contains(description));
    }

    readonly Term[][] branches;

    public SignalFilter(string query)
    {
        branches = query.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(group => group.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(word => new Term(word)).ToArray()).ToArray();
    }

    public bool Matches(Signal signal) => Matches(signal.Name, signal.Column, signal.Description);

    public bool Matches(string name, string column = "", string description = "") =>
        branches.Length == 0 || branches.Any(group => group.All(term => term.Matches(name, column, description)));
}
