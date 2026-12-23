using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LitJson;
using UnityEngine;

namespace VisualNovelTool.Runtime.IO
{
    public static class JsonHelper
    {
        // 统一优先走 Unity 内置 JsonUtility，避免 LitJson 在部分数值类型导出时出现递归深度异常。
        private const int PrettyIndentSize = 2;

        public static string ToJson<T>(T value, bool prettyPrint = true)
        {
            if (value == null)
            {
                return "null";
            }

            try
            {
                string unityJson = JsonUtility.ToJson(value, prettyPrint);
                if (!string.IsNullOrEmpty(unityJson) && !string.Equals(unityJson, "{}", StringComparison.Ordinal))
                {
                    return DecodeUnicodeEscapes(unityJson);
                }
            }
            catch (Exception)
            {
                // Unity JsonUtility 不支持的结构再回退给 LitJson，保持旧接口兼容。
            }

            string json;
            if (!prettyPrint)
            {
                json = JsonMapper.ToJson(value);
            }
            else
            {
                using StringWriter stringWriter = new StringWriter();
                JsonWriter jsonWriter = new JsonWriter(stringWriter)
                {
                    PrettyPrint = true,
                    IndentValue = PrettyIndentSize
                };

                JsonMapper.ToJson(value, jsonWriter);
                json = stringWriter.ToString();
            }

            // LitJson 默认会把中文转成 \uXXXX，这里只还原 Unicode 字符本身，保留其他 JSON 转义不变。
            return DecodeUnicodeEscapes(json);
        }

        public static T FromJson<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return default;
            }

            try
            {
                T value = JsonUtility.FromJson<T>(json);
                if (!IsDefaultValue(value))
                {
                    return value;
                }
            }
            catch (Exception)
            {
                // Unity JsonUtility 读取失败时，回退到 LitJson 兼容旧数据。
            }

            return JsonMapper.ToObject<T>(json);
        }

        public static bool TryFromJson<T>(string json, out T value)
        {
            try
            {
                value = FromJson<T>(json);
                return true;
            }
            catch (Exception)
            {
                value = default;
                return false;
            }
        }

        private static bool IsDefaultValue<T>(T value)
        {
            if (value == null)
            {
                return true;
            }

            return EqualityComparer<T>.Default.Equals(value, default);
        }

        private static string DecodeUnicodeEscapes(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return json;
            }

            StringBuilder stringBuilder = new StringBuilder(json.Length);

            for (int i = 0; i < json.Length; i++)
            {
                if (!IsUnicodeEscapeStart(json, i))
                {
                    stringBuilder.Append(json[i]);
                    continue;
                }

                string unicodeHex = json.Substring(i + 2, 4);
                stringBuilder.Append((char)Convert.ToInt32(unicodeHex, 16));
                i += 5;
            }

            return stringBuilder.ToString();
        }

        private static bool IsUnicodeEscapeStart(string json, int index)
        {
            if (json[index] != '\\' || index + 5 >= json.Length)
            {
                return false;
            }

            if (json[index + 1] != 'u' && json[index + 1] != 'U')
            {
                return false;
            }

            // 只有当前反斜杠不是被前面的反斜杠转义时，才说明它真的是 Unicode 转义起点。
            if (!HasEvenContinuousBackslashesBefore(json, index))
            {
                return false;
            }

            for (int i = index + 2; i < index + 6; i++)
            {
                if (!Uri.IsHexDigit(json[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool HasEvenContinuousBackslashesBefore(string text, int index)
        {
            int slashCount = 0;

            for (int i = index - 1; i >= 0; i--)
            {
                if (text[i] != '\\')
                {
                    break;
                }

                slashCount++;
            }

            return slashCount % 2 == 0;
        }
    }
}
