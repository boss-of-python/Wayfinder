using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Wayfinder.Core
{
    /// <summary>
    /// A flat string table: <c>{ "map.route_road": "…", … }</c>. Parsed by hand so the
    /// engine-free Core assembly gains no JSON dependency, and so a malformed table fails
    /// loudly at content load instead of silently putting keys on screen.
    /// </summary>
    public sealed class LocalizationTable
    {
        readonly Dictionary<string, string> _entries = new Dictionary<string, string>(StringComparer.Ordinal);

        public static readonly LocalizationTable Empty = new LocalizationTable();

        public int Count => _entries.Count;

        public IEnumerable<string> Keys => _entries.Keys;

        public bool Has(string key) => !string.IsNullOrEmpty(key) && _entries.ContainsKey(key);

        public bool TryGet(string key, out string text)
        {
            text = string.Empty;
            if (string.IsNullOrEmpty(key)) return false;
            return _entries.TryGetValue(key, out text) && !string.IsNullOrEmpty(text);
        }

        public void Set(string key, string text)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("localization key required", nameof(key));
            _entries[key] = text ?? string.Empty;
        }

        /// <summary>Keys a caller asked for that this table does not have (tests and validation).</summary>
        public List<string> Missing(IEnumerable<string> keys)
        {
            var missing = new List<string>();
            if (keys == null) return missing;
            foreach (var key in keys)
                if (!Has(key) && !missing.Contains(key)) missing.Add(key);
            return missing;
        }

        /// <summary>Parses a flat JSON object of string values. Throws on anything else.</summary>
        public static LocalizationTable FromJson(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            var table = new LocalizationTable();
            int i = 0;
            SkipWhitespace(json, ref i);
            Expect(json, ref i, '{');
            SkipWhitespace(json, ref i);
            if (i < json.Length && json[i] == '}')
            {
                i++;
                return table;
            }

            while (true)
            {
                SkipWhitespace(json, ref i);
                string key = ReadString(json, ref i);
                SkipWhitespace(json, ref i);
                Expect(json, ref i, ':');
                SkipWhitespace(json, ref i);
                string value = ReadString(json, ref i);
                // Keys that start with an underscore are authoring notes, not UI strings.
                if (!key.StartsWith("_", StringComparison.Ordinal)) table.Set(key, value);
                SkipWhitespace(json, ref i);
                if (i >= json.Length) throw new FormatException("localization table ended inside the object");
                char next = json[i++];
                if (next == '}') break;
                if (next != ',') throw new FormatException($"localization table: expected ',' or '}}' at {i}");
            }
            return table;
        }

        static void SkipWhitespace(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r' || s[i] == '\uFEFF')) i++;
        }

        static void Expect(string s, ref int i, char c)
        {
            if (i >= s.Length || s[i] != c)
                throw new FormatException($"localization table: expected '{c}' at {i}");
            i++;
        }

        static string ReadString(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                if (i >= s.Length) break;
                char esc = s[i++];
                switch (esc)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("localization table: truncated \\u escape");
                        sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                        i += 4;
                        break;
                    default: throw new FormatException($"localization table: unknown escape '\\{esc}'");
                }
            }
            throw new FormatException("localization table: unterminated string");
        }
    }

    /// <summary>
    /// The process-wide string lookup (§19 localization, KI-012).
    ///
    /// Every call site passes its English text as the fallback, so a missing table, a
    /// missing key or a half-translated language degrades to exactly the string the game
    /// showed before localization existed — never to a raw key on screen. Tests scan the
    /// source for <c>Loc.Get("…")</c> literals and fail when one is not in the table, so
    /// the fallback is a safety net rather than the normal path.
    /// </summary>
    public static class Loc
    {
        public const string FallbackLanguage = "en";
        public const string FilePrefix = "loc_";
        public const string FileExtension = ".json";
        public const string FileName = "loc_en.json";

        /// <summary>Every shipped table, by BCP-47-ish language code, English first.</summary>
        static readonly Dictionary<string, LocalizationTable> _tables =
            new Dictionary<string, LocalizationTable>(StringComparer.Ordinal);

        static readonly List<string> _languages = new List<string>();

        /// <summary>Active table. Empty by default, which makes every call return its fallback.</summary>
        public static LocalizationTable Table { get; private set; } = LocalizationTable.Empty;

        public static string Language { get; private set; } = FallbackLanguage;

        /// <summary>
        /// The languages that actually have a table loaded, English first (REM-010). The settings
        /// row cycles this list, so a build that ships one table has nothing to pick from rather
        /// than a control that changes nothing.
        /// </summary>
        public static IReadOnlyList<string> Languages => _languages;

        /// <summary>True when the file name is one of this project's string tables (<c>loc_xx.json</c>).</summary>
        public static bool IsTableFileName(string fileName) =>
            !string.IsNullOrEmpty(fileName) &&
            fileName.IndexOf('/') < 0 && fileName.IndexOf('\\') < 0 &&     // a name, not a path
            fileName.StartsWith(FilePrefix, StringComparison.Ordinal) &&
            fileName.EndsWith(FileExtension, StringComparison.Ordinal) &&
            fileName.Length > FilePrefix.Length + FileExtension.Length;

        /// <summary><c>loc_es.json</c> → <c>es</c>. Empty when the name is not a table name.</summary>
        public static string LanguageFromFileName(string fileName)
        {
            if (!IsTableFileName(fileName)) return string.Empty;
            return fileName.Substring(FilePrefix.Length, fileName.Length - FilePrefix.Length - FileExtension.Length);
        }

        public static string FileNameFor(string language) =>
            FilePrefix + (string.IsNullOrEmpty(language) ? FallbackLanguage : language) + FileExtension;

        /// <summary>
        /// Parses and registers a table for a language without making it active. A malformed table
        /// throws here, at content load, rather than mid-HUD.
        /// </summary>
        public static LocalizationTable Register(string language, string json)
        {
            string code = string.IsNullOrEmpty(language) ? FallbackLanguage : language;
            var table = string.IsNullOrEmpty(json) ? LocalizationTable.Empty : LocalizationTable.FromJson(json);
            _tables[code] = table;
            if (!_languages.Contains(code))
            {
                _languages.Add(code);
                // English always sits first so "no language chosen" and the settings cycle both
                // start from the fallback; the rest are ordinal so the order is deterministic.
                _languages.Sort((a, b) =>
                    a == FallbackLanguage ? -1 : b == FallbackLanguage ? 1 : string.CompareOrdinal(a, b));
            }
            return table;
        }

        /// <summary>
        /// Switches the active table to <paramref name="language"/>. Returns false (and falls back
        /// to English) when no table is registered for it, so a settings file from a build that
        /// shipped more languages degrades to English instead of to raw keys.
        /// </summary>
        public static bool UseLanguage(string language)
        {
            string code = string.IsNullOrEmpty(language) ? FallbackLanguage : language;
            if (_tables.TryGetValue(code, out var table) && table.Count > 0)
            {
                Table = table;
                Language = code;
                return true;
            }
            Language = FallbackLanguage;
            Table = _tables.TryGetValue(FallbackLanguage, out var english) ? english : LocalizationTable.Empty;
            return false;
        }

        /// <summary>
        /// The language's own name for display in the picker ("English", "Español"), read from that
        /// table's <c>language.name</c> key and falling back to the code.
        /// </summary>
        public static string DisplayName(string language)
        {
            string code = string.IsNullOrEmpty(language) ? FallbackLanguage : language;
            if (_tables.TryGetValue(code, out var table) && table.TryGet("language.name", out var text) &&
                !string.IsNullOrEmpty(text))
                return text;
            return code;
        }

        /// <summary>Forgets every registered table (tests, and a content reload).</summary>
        public static void Clear()
        {
            _tables.Clear();
            _languages.Clear();
            Table = LocalizationTable.Empty;
            Language = FallbackLanguage;
        }

        public static void Use(LocalizationTable table, string language = FallbackLanguage)
        {
            Table = table ?? LocalizationTable.Empty;
            Language = string.IsNullOrEmpty(language) ? FallbackLanguage : language;
        }

        /// <summary>
        /// Registers and activates JSON text for a language (the content's <c>loc_xx.json</c>).
        /// English is the fallback, so it is what an unknown language degrades to.
        /// </summary>
        public static LocalizationTable Load(string json, string language = FallbackLanguage)
        {
            string code = string.IsNullOrEmpty(language) ? FallbackLanguage : language;
            var table = Register(code, json);
            Use(table, code);
            return table;
        }

        /// <summary>Localized text, or the caller's English text when the key is absent.</summary>
        public static string Get(string key, string englishFallback) =>
            Table.TryGet(key, out var text) ? text : englishFallback;

        /// <summary>Localized text, or the key itself, where a fallback makes no sense (the tests catch it).</summary>
        public static string Get(string key) => Table.TryGet(key, out var text) ? text : key;

        /// <summary>Formatted variant for the <c>{0}</c>-style strings the HUD builds.</summary>
        public static string Format(string key, string englishFallback, params object[] args) =>
            string.Format(CultureInfo.InvariantCulture, Get(key, englishFallback), args);
    }
}
