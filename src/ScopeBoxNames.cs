using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace RevitScopeBoxCopy
{
    internal sealed class ScopeBoxNames
    {
        private const string Number = @"([0-9]+(?:[a-zа-яё](?![\p{L}\p{N}]))?)(?![\p{L}\p{N}])";
        private static readonly Regex Building = new Regex(
            @"(?<![\p{L}\p{N}])(?:корпус|корп\.?|building|[кk])(?:[\s_-]|№)*" + Number,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Section = new Regex(
            @"(?<![\p{L}\p{N}])(?:секция|секц\.?|section|с)(?:[\s_-]|№)*" + Number,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex BuildingNumber = new Regex("^" + Number + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private readonly HashSet<string> usedNames;

        public ScopeBoxNames(IEnumerable<string> existingNames)
        {
            usedNames = new HashSet<string>(existingNames, StringComparer.OrdinalIgnoreCase);
        }

        public static string Suggest(string sourceName, string linkName, string projectBuilding)
        {
            string building = Find(Building, sourceName) ?? Find(Building, linkName)
                ?? Find(Building, projectBuilding) ?? Find(BuildingNumber, projectBuilding?.Trim());
            string section = Find(Section, sourceName) ?? Find(Section, linkName);

            if (building != null)
                return section == null ? $"Корпус {building}" : $"Корпус {building}, секция {section}";

            return section == null ? sourceName : $"Секция {section}";
        }

        private static string Find(Regex pattern, string name)
        {
            Match match = pattern.Match(name ?? string.Empty);
            return match.Success ? match.Groups[1].Value.ToUpperInvariant() : null;
        }

        public string Reserve(string sourceName)
        {
            string candidate = sourceName;
            for (int index = 1; !usedNames.Add(candidate); index++)
            {
                candidate = index == 1 ? $"{sourceName} (копия)" : $"{sourceName} (копия {index})";
            }

            return candidate;
        }
    }
}
