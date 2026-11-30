// Port of blunted2/src/base/properties.{hpp,cpp} - a string -> string map with typed getters.
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.

using System;
using System.Collections.Generic;

namespace GameplayFootball.Blunted
{
    public sealed class Properties
    {
        readonly SortedDictionary<string, string> properties = new SortedDictionary<string, string>(StringComparer.Ordinal);

        public bool Exists(string name) { return properties.ContainsKey(name); }

        public void Set(string name, string value) { properties[name] = value; }
        public void Set(string name, float value) { Set(name, StringUtils.real_to_str(value)); }
        public void SetBool(string name, bool value) { Set(name, value ? "true" : "false"); }

        public string Get(string name, string defaultValue = "")
        {
            return properties.TryGetValue(name, out string v) ? v : defaultValue;
        }

        public bool GetBool(string name, bool defaultValue = false)
        {
            if (!properties.TryGetValue(name, out string v)) return defaultValue;
            return v == "true";
        }

        public float GetReal(string name, float defaultValue = 0)
        {
            if (!properties.TryGetValue(name, out string v)) return defaultValue;
            return (float)StringUtils.atof(v);
        }

        public int GetInt(string name, int defaultValue = 0)
        {
            if (!properties.TryGetValue(name, out string v)) return defaultValue;
            return (int)Math.Floor(StringUtils.atof(v));
        }

        public Vector3 GetVector3(string name, Vector3 defaultValue)
        {
            if (Exists(name)) return StringUtils.GetVectorFromString(Get(name));
            return defaultValue;
        }

        public IEnumerable<KeyValuePair<string, string>> GetAll() { return properties; }

        public Properties Clone()
        {
            var p = new Properties();
            foreach (var kv in properties) p.properties.Add(kv.Key, kv.Value);
            return p;
        }
    }
}
