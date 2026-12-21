using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace IndustrialRaft.Utils
{
    public sealed class JsonParseException : Exception
    {
        public int Line { get; private set; }
        public int Column { get; private set; }

        public JsonParseException(string message, int line, int column)
            : base(string.Format("JSON parse error at line {0}, column {1}: {2}", line, column, message))
        {
            Line = line;
            Column = column;
        }
    }

    /// <summary>
    /// 零外部依赖的轻量 RFC 8259 JSON 解析器（兼容 C# 5 / .NET Framework 4.x 与无 Unity 单元测试）：
    /// - 对象解析为 Dictionary&lt;string, object&gt;
    /// - 数组解析为 List&lt;object&gt;
    /// - 整数解析为 long，浮点/科学计数法解析为 double
    /// - 遇到任意语法错误立即抛出含精确行列号的 JsonParseException，绝不静默吞错。
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string json)
        {
            if (json == null)
            {
                throw new JsonParseException("Input JSON is null.", 1, 1);
            }

            Parser parser = new Parser(json);
            object value = parser.ParseValue();
            parser.SkipWhitespace();
            if (!parser.IsAtEnd)
            {
                throw parser.Error("Unexpected trailing character '" + parser.Current + "'.");
            }
            return value;
        }

        private sealed class Parser
        {
            private readonly string _text;
            private readonly int _length;
            private int _pos;
            private int _line = 1;
            private int _col = 1;

            public Parser(string text)
            {
                _text = text;
                _length = text.Length;
                if (_length > 0 && _text[0] == '\uFEFF')
                {
                    _pos = 1;
                }
            }

            public bool IsAtEnd
            {
                get { return _pos >= _length; }
            }

            public char Current
            {
                get { return _pos < _length ? _text[_pos] : '\0'; }
            }

            public JsonParseException Error(string message)
            {
                return new JsonParseException(message, _line, _col);
            }

            public void SkipWhitespace()
            {
                while (_pos < _length)
                {
                    char c = _text[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                    {
                        Advance();
                    }
                    else
                    {
                        break;
                    }
                }
            }

            private char Advance()
            {
                char c = _text[_pos++];
                if (c == '\n')
                {
                    _line++;
                    _col = 1;
                }
                else
                {
                    _col++;
                }
                return c;
            }

            public object ParseValue()
            {
                SkipWhitespace();
                if (IsAtEnd)
                {
                    throw Error("Unexpected end of JSON input.");
                }

                char c = Current;
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't') return ParseLiteral("true", true);
                if (c == 'f') return ParseLiteral("false", false);
                if (c == 'n') return ParseLiteral("null", null);
                if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();

                throw Error("Unexpected token starting with '" + c + "'.");
            }

            private Dictionary<string, object> ParseObject()
            {
                Advance(); // '{'
                Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWhitespace();
                if (!IsAtEnd && Current == '}')
                {
                    Advance();
                    return dict;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (IsAtEnd || Current != '"')
                    {
                        throw Error("Expected string property name in object.");
                    }

                    string key = ParseString();
                    SkipWhitespace();
                    if (IsAtEnd || Current != ':')
                    {
                        throw Error("Expected ':' after property name '" + key + "'.");
                    }
                    Advance(); // ':'

                    object val = ParseValue();
                    dict[key] = val;

                    SkipWhitespace();
                    if (IsAtEnd)
                    {
                        throw Error("Unterminated JSON object.");
                    }
                    if (Current == '}')
                    {
                        Advance();
                        return dict;
                    }
                    if (Current != ',')
                    {
                        throw Error("Expected ',' or '}' in object, found '" + Current + "'.");
                    }
                    Advance(); // ','
                }
            }

            private List<object> ParseArray()
            {
                Advance(); // '['
                List<object> list = new List<object>();
                SkipWhitespace();
                if (!IsAtEnd && Current == ']')
                {
                    Advance();
                    return list;
                }

                while (true)
                {
                    object val = ParseValue();
                    list.Add(val);

                    SkipWhitespace();
                    if (IsAtEnd)
                    {
                        throw Error("Unterminated JSON array.");
                    }
                    if (Current == ']')
                    {
                        Advance();
                        return list;
                    }
                    if (Current != ',')
                    {
                        throw Error("Expected ',' or ']' in array, found '" + Current + "'.");
                    }
                    Advance(); // ','
                }
            }

            private string ParseString()
            {
                Advance(); // '"'
                StringBuilder sb = new StringBuilder();
                while (!IsAtEnd)
                {
                    char c = Advance();
                    if (c == '"')
                    {
                        return sb.ToString();
                    }
                    if (c == '\\')
                    {
                        if (IsAtEnd)
                        {
                            throw Error("Unterminated escape sequence in string.");
                        }
                        char esc = Advance();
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
                                if (_pos + 4 > _length)
                                {
                                    throw Error("Incomplete unicode escape sequence.");
                                }
                                string hex = _text.Substring(_pos, 4);
                                int code;
                                if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                {
                                    throw Error("Invalid unicode escape '\\u" + hex + "'.");
                                }
                                for (int k = 0; k < 4; k++) Advance();
                                sb.Append((char)code);
                                break;
                            default:
                                throw Error("Invalid escape character '\\" + esc + "'.");
                        }
                    }
                    else if (c < 0x20)
                    {
                        throw Error("Unescaped control character in string.");
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                throw Error("Unterminated string literal.");
            }

            private object ParseLiteral(string literal, object result)
            {
                for (int i = 0; i < literal.Length; i++)
                {
                    if (IsAtEnd || Current != literal[i])
                    {
                        throw Error("Invalid literal token, expected '" + literal + "'.");
                    }
                    Advance();
                }
                return result;
            }

            private object ParseNumber()
            {
                int start = _pos;
                bool isFloat = false;

                if (!IsAtEnd && Current == '-')
                {
                    Advance();
                }

                if (IsAtEnd)
                {
                    throw Error("Incomplete number literal.");
                }

                if (Current == '0')
                {
                    Advance();
                }
                else if (Current >= '1' && Current <= '9')
                {
                    while (!IsAtEnd && Current >= '0' && Current <= '9')
                    {
                        Advance();
                    }
                }
                else
                {
                    throw Error("Invalid number literal.");
                }

                if (!IsAtEnd && Current == '.')
                {
                    isFloat = true;
                    Advance();
                    if (IsAtEnd || Current < '0' || Current > '9')
                    {
                        throw Error("Expected digit after decimal point.");
                    }
                    while (!IsAtEnd && Current >= '0' && Current <= '9')
                    {
                        Advance();
                    }
                }

                if (!IsAtEnd && (Current == 'e' || Current == 'E'))
                {
                    isFloat = true;
                    Advance();
                    if (!IsAtEnd && (Current == '+' || Current == '-'))
                    {
                        Advance();
                    }
                    if (IsAtEnd || Current < '0' || Current > '9')
                    {
                        throw Error("Expected digit in exponent.");
                    }
                    while (!IsAtEnd && Current >= '0' && Current <= '9')
                    {
                        Advance();
                    }
                }

                string raw = _text.Substring(start, _pos - start);
                if (!isFloat)
                {
                    long lVal;
                    if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out lVal))
                    {
                        return lVal;
                    }
                }

                double dVal;
                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out dVal))
                {
                    return dVal;
                }

                throw Error("Failed to parse number '" + raw + "'.");
            }
        }
    }
}
