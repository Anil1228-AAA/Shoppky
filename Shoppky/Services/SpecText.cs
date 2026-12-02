using System.Text;
using Shoppky.Models;

namespace Shoppky.Services
{
    /// <summary>
    /// Converts specifications to and from the admin's plain-text format, one spec per line:
    /// <c>Group | Name | Value</c>, or <c>Name | Value</c> (group defaults to "General").
    /// Blank lines and lines starting with # are ignored.
    /// </summary>
    public static class SpecText
    {
        public const int MaxSpecs = 200;

        public sealed record ParseResult(List<ProductSpec> Specs, List<string> Errors);

        public static ParseResult Parse(string? text)
        {
            var specs = new List<ProductSpec>();
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(text))
                return new ParseResult(specs, errors);

            var lines = text.Replace("\r\n", "\n").Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                    continue;

                var parts = line.Split('|', StringSplitOptions.TrimEntries);
                string group, name, value;
                switch (parts.Length)
                {
                    case 2:
                        (group, name, value) = (SpecGroups.Default, parts[0], parts[1]);
                        break;
                    case 3:
                        (group, name, value) = (parts[0].Length == 0 ? SpecGroups.Default : parts[0], parts[1], parts[2]);
                        break;
                    default:
                        errors.Add($"Line {i + 1}: expected \"Group | Name | Value\" or \"Name | Value\".");
                        continue;
                }

                if (name.Length == 0 || value.Length == 0)
                {
                    errors.Add($"Line {i + 1}: name and value cannot be empty.");
                    continue;
                }
                if (group.Length > 100 || name.Length > 100 || value.Length > 500)
                {
                    errors.Add($"Line {i + 1}: too long (group and name max 100 characters, value max 500).");
                    continue;
                }

                specs.Add(new ProductSpec { Group = group, Name = name, Value = value, SortOrder = specs.Count });
            }

            if (specs.Count > MaxSpecs)
                errors.Add($"At most {MaxSpecs} specifications are allowed.");

            return new ParseResult(specs, errors);
        }

        public static string Format(IEnumerable<ProductSpec> specs)
        {
            var sb = new StringBuilder();
            foreach (var s in specs.OrderBy(s => s.SortOrder))
                sb.Append(s.Group).Append(" | ").Append(s.Name).Append(" | ").Append(s.Value).Append('\n');
            return sb.ToString();
        }
    }
}
