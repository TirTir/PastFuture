using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace PastFuture.Infrastructure.Persistence
{
    /// <summary>
    /// JSON of the save DTOs with Newtonsoft (ADR-588). Strict both ways: every property must be present (a missing one is
    /// an error, not a default, 16-16 "누락된 필드에 근거 없이 기본값 부여 금지"), an unknown one is an error, no type names
    /// are read or written. Output is UTF-8 without BOM, indented; the same object always gives the same bytes.
    /// </summary>
    public static class SaveJson
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            MissingMemberHandling = MissingMemberHandling.Error,
            NullValueHandling = NullValueHandling.Include,
            TypeNameHandling = TypeNameHandling.None,
            DateParseHandling = DateParseHandling.None,
            FloatParseHandling = FloatParseHandling.Double,
            MaxDepth = 64,
            Formatting = Formatting.Indented,
            ContractResolver = new StrictContractResolver(),
        };

        /// <summary>The JSON of <paramref name="value"/>; line ends are "\n" on every platform, so the bytes and hashes do not depend on it.</summary>
        public static byte[] ToBytes<T>(T value)
        {
            var serializer = JsonSerializer.Create(Settings);
            using (var text = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" })
            {
                using (var writer = new JsonTextWriter(text) { Formatting = Formatting.Indented })
                {
                    serializer.Serialize(writer, value, typeof(T));
                }

                return Utf8.GetBytes(text.ToString());
            }
        }

        /// <summary>The object, or a <see cref="SaveFormatException"/> if the bytes are not exactly a <typeparamref name="T"/>.</summary>
        public static T FromBytes<T>(byte[] bytes)
            where T : class
        {
            try
            {
                return JsonConvert.DeserializeObject<T>(Utf8.GetString(bytes), Settings)
                       ?? throw new SaveFormatException($"{typeof(T).Name} is empty.");
            }
            catch (Exception e) when (e is JsonException || e is DecoderFallbackException || e is ArgumentException || e is InvalidCastException)
            {
                throw new SaveFormatException($"{typeof(T).Name} is not valid: {e.Message}", e);
            }
        }

        public static string Sha256(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(bytes);
                var text = new StringBuilder(hash.Length * 2);
                foreach (var b in hash)
                {
                    text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                }

                return text.ToString();
            }
        }

        private sealed class StrictContractResolver : DefaultContractResolver
        {
            protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
            {
                var property = base.CreateProperty(member, memberSerialization);
                var type = property.PropertyType;
                var nullable = type != null && (!type.IsValueType || Nullable.GetUnderlyingType(type) != null);
                property.Required = nullable ? Required.AllowNull : Required.Always;
                return property;
            }
        }
    }

    /// <summary>Save bytes that are not the expected JSON.</summary>
    public sealed class SaveFormatException : IOException
    {
        public SaveFormatException(string message)
            : base(message)
        {
        }

        public SaveFormatException(string message, Exception inner)
            : base(message, inner)
        {
        }
    }
}
