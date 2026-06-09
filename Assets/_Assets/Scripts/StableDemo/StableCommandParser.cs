using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace HoloLensApp.StableDemo
{
    public static class StableCommandParser
    {
        public const int MaxSupportedCount = 10;

        private static readonly Dictionary<string, int> NumberWords = new Dictionary<string, int>
        {
            { "bir", 1 }, { "one", 1 },
            { "iki", 2 }, { "two", 2 },
            { "uc", 3 }, { "three", 3 },
            { "dort", 4 }, { "four", 4 },
            { "bes", 5 }, { "five", 5 },
            { "alti", 6 }, { "six", 6 },
            { "yedi", 7 }, { "seven", 7 },
            { "sekiz", 8 }, { "eight", 8 },
            { "dokuz", 9 }, { "nine", 9 },
            { "on", 10 }, { "ten", 10 }
        };

        public static bool TryParse(string rawText, out StableGeometryCommand command, out string error)
        {
            command = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(rawText))
            {
                error = "Command is empty.";
                return false;
            }

            string normalized = Normalize(rawText);
            string compact = normalized.Replace(" ", string.Empty);

            StableDemoAction action = DetectAction(normalized, compact);
            if (action == StableDemoAction.Reset)
            {
                command = StableGeometryCommand.Reset();
                command.SourceText = rawText;
                return true;
            }

            if (action == StableDemoAction.Union ||
                action == StableDemoAction.Intersection ||
                action == StableDemoAction.Subtraction)
            {
                command = StableGeometryCommand.Operation(action);
                command.SourceText = rawText;
                return true;
            }

            if (!TryReadCount(normalized, compact, out int count, out error))
                return false;

            StableDemoShape shape = DetectShape(normalized, compact);
            command = StableGeometryCommand.Create(shape, count);
            command.SourceText = rawText;
            command.FormInteraction = "detachment";
            command.OrganizationSchema = count > 1 ? "linear" : "central";
            command.DesignPrinciple = count > 1 ? "rhythm" : "proportion";
            command.SubPrinciple = count > 1 ? "repetition" : "scale";
            return true;
        }

        public static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            string normalized = value.Trim()
                .Replace("İ", "I")
                .Replace("ı", "i")
                .Replace("Ş", "S")
                .Replace("ş", "s")
                .Replace("Ğ", "G")
                .Replace("ğ", "g")
                .Replace("Ü", "U")
                .Replace("ü", "u")
                .Replace("Ö", "O")
                .Replace("ö", "o")
                .Replace("Ç", "C")
                .Replace("ç", "c")
                .ToLowerInvariant();

            normalized = Regex.Replace(normalized, @"[^a-z0-9]+", " ");
            return Regex.Replace(normalized, @"\s+", " ").Trim();
        }

        private static StableDemoAction DetectAction(string normalized, string compact)
        {
            if (ContainsAny(compact, "sifirla", "temizle", "reset", "clear"))
                return StableDemoAction.Reset;

            if (ContainsAny(compact, "birlestir", "birles", "merge", "union", "combine", "join"))
                return StableDemoAction.Union;

            if (ContainsAny(compact, "kesistir", "kesisim", "kesis", "intersect", "intersection"))
                return StableDemoAction.Intersection;

            if (ContainsAny(compact, "cikar", "cikarma", "eksilt", "eksil", "subtract", "subtraction", "difference"))
                return StableDemoAction.Subtraction;

            return StableDemoAction.Create;
        }

        private static StableDemoShape DetectShape(string normalized, string compact)
        {
            if (compact.Contains("ucgenprizma") || compact.Contains("triangularprism") ||
                compact.Contains("triangleprism") || compact.Contains("prism"))
                return StableDemoShape.TriangularPrism;

            if (compact.Contains("silindir") || compact.Contains("cylinder"))
                return StableDemoShape.Cylinder;

            if (compact.Contains("kure") || compact.Contains("sphere") || compact.Contains("ball"))
                return StableDemoShape.Sphere;

            return StableDemoShape.Cube;
        }

        private static bool TryReadCount(string normalized, string compact, out int count, out string error)
        {
            count = 1;
            error = string.Empty;

            Match digit = Regex.Match(normalized, @"(?<!\d)(\d+)(?!\d)");
            if (digit.Success)
            {
                if (!int.TryParse(digit.Value, out count) || count < 1 || count > MaxSupportedCount)
                {
                    error = $"Count '{digit.Value}' is outside the supported range 1-{MaxSupportedCount}.";
                    return false;
                }

                return true;
            }

            string[] tokens = normalized.Split(' ');
            for (int i = 0; i < tokens.Length; i++)
            {
                if (NumberWords.TryGetValue(tokens[i], out count))
                    return true;
            }

            foreach (KeyValuePair<string, int> number in NumberWords)
            {
                if (ContainsCompactNumberShape(compact, number.Key))
                {
                    count = number.Value;
                    return true;
                }
            }

            count = 1;
            return true;
        }

        private static bool ContainsCompactNumberShape(string compact, string number)
        {
            return compact.Contains(number + "kup") ||
                   compact.Contains(number + "cube") ||
                   compact.Contains(number + "silindir") ||
                   compact.Contains(number + "cylinder") ||
                   compact.Contains(number + "kure") ||
                   compact.Contains(number + "sphere") ||
                   compact.Contains(number + "ucgen") ||
                   compact.Contains(number + "triangle") ||
                   compact.Contains(number + "prism");
        }

        private static bool ContainsAny(string value, params string[] needles)
        {
            for (int i = 0; i < needles.Length; i++)
            {
                if (value.Contains(needles[i]))
                    return true;
            }

            return false;
        }
    }
}
