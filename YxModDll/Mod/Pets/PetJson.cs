using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace YxModDll.Mod.Pets
{
    // Pure managed reader: Unity 2017's JsonUtility drops nested custom arrays in
    // the protected runtime. JSON is data only; no reflection or type activation.
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class PetJson
    {
        private readonly string text;
        private int pos, depth;
        private PetJson(string value) { text = value; }
        internal static object Parse(string text)
        {
            if (text == null || text.Length > 4 * 1024 * 1024) throw new FormatException("宠物清单为空或超过 4MB");
            var reader = new PetJson(text.TrimStart('\uFEFF'));
            object result = reader.Value(); reader.Space();
            if (reader.pos != reader.text.Length) throw reader.Error();
            return result;
        }
        private FormatException Error() => new FormatException("宠物 JSON 格式错误，位置 " + pos);
        private void Space() { while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++; }
        private bool Take(char c) { Space(); if (pos < text.Length && text[pos] == c) { pos++; return true; } return false; }
        private object Value()
        {
            Space(); if (pos == text.Length || ++depth > 48) throw Error();
            object value;
            switch (text[pos])
            {
                case '{':
                    pos++; var map = new Dictionary<string, object>(StringComparer.Ordinal);
                    if (!Take('}')) do { Space(); string key = String(); if (!Take(':') || map.ContainsKey(key)) throw Error(); map.Add(key, Value()); if (Take('}')) { depth--; return map; } } while (Take(','));
                    else { depth--; return map; }
                    throw Error();
                case '[':
                    pos++; var list = new List<object>();
                    if (!Take(']')) do { list.Add(Value()); if (Take(']')) { depth--; return list; } } while (Take(','));
                    else { depth--; return list; }
                    throw Error();
                case '"': value = String(); break;
                case 't': Literal("true"); value = true; break;
                case 'f': Literal("false"); value = false; break;
                case 'n': Literal("null"); value = null; break;
                default:
                    int start = pos;
                    if (text[pos] == '-') pos++;
                    if (pos == text.Length || !char.IsDigit(text[pos])) throw Error();
                    if (text[pos] == '0') pos++; else while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9') pos++;
                    if (pos < text.Length && text[pos] == '.') { pos++; int digits = pos; while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9') pos++; if (digits == pos) throw Error(); }
                    if (pos < text.Length && (text[pos] == 'e' || text[pos] == 'E')) { pos++; if (pos < text.Length && (text[pos] == '+' || text[pos] == '-')) pos++; int digits = pos; while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9') pos++; if (digits == pos) throw Error(); }
                    double number;
                    if (!double.TryParse(text.Substring(start, pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out number) || double.IsInfinity(number) || double.IsNaN(number)) throw Error();
                    value = number; break;
            }
            depth--; return value;
        }
        private void Literal(string value) { if (pos + value.Length > text.Length || text.Substring(pos, value.Length) != value) throw Error(); pos += value.Length; }
        private string String()
        {
            if (pos >= text.Length || text[pos++] != '"') throw Error();
            var result = new StringBuilder();
            while (pos < text.Length)
            {
                char c = text[pos++]; if (c == '"') return result.ToString(); if (c < 32) throw Error();
                if (c != '\\') { result.Append(c); continue; }
                if (pos == text.Length) throw Error();
                switch (text[pos++])
                {
                    case '"': result.Append('"'); break; case '\\': result.Append('\\'); break; case '/': result.Append('/'); break;
                    case 'b': result.Append('\b'); break; case 'f': result.Append('\f'); break; case 'n': result.Append('\n'); break;
                    case 'r': result.Append('\r'); break; case 't': result.Append('\t'); break;
                    case 'u':
                        ushort code;
                        if (pos + 4 > text.Length || !ushort.TryParse(text.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)) throw Error();
                        result.Append((char)code); pos += 4; break;
                    default: throw Error();
                }
            }
            throw Error();
        }
    }
}
