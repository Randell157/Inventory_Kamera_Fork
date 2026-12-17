using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Configuration;
using System.IO;
using System.Windows.Forms;

namespace InventoryKamera.Properties
{
    /// <summary>
    /// Simple JSON SettingsProvider with only support of 
    /// <see cref="SettingsSerializeAs.String"/> and <see cref="SettingsSerializeAs.Xml"/> 
    /// serialized properties 
    /// with scoping attribute <see cref="UserScopedSettingAttribute"/>
    /// </summary>
    /// <exception cref="ConfigurationErrorsException"></exception>
    public class JsonUserSettingsProvider : SettingsProvider
    {
        public static string SettingsFileName => "settings.json";

        public static string SettingsDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Path.GetFileNameWithoutExtension(Application.ExecutablePath));

        // Tests point this at a copy of a settings file, so they never read or write the real one.
        internal static string FileForTests;

        private static string SettingsFile => FileForTests ?? Path.Combine(SettingsDirectory, SettingsFileName);

        private static List<SettingsSerializeAs> validSerializations;

        private static bool? hadSettingsBeforeThisLaunch;

        // Whether a readable settings file was there the first time settings were read in this launch.
        // Recorded then, because the window saves settings before the scan speed is loaded, which would
        // make every launch look like an existing install. False means a brand-new install (or a broken file).
        public static bool HadSettingsBeforeThisLaunch => hadSettingsBeforeThisLaunch ?? false;

        // Reads a settings file. False, with empty settings, when it is missing or not valid JSON.
        internal static bool TryRead(string path, out JObject settings)
        {
            settings = new JObject();
            if (!File.Exists(path)) return false;
            try
            {
                settings = JObject.Parse(File.ReadAllText(path));
                return true;
            }
            catch (JsonReaderException)
            {
                return false;   // Using default settings because the file isn't valid JSON
            }
        }

        public override string ApplicationName
        {
            get => Path.GetFileNameWithoutExtension(Application.ExecutablePath);
            set { }
        }

        public override string Name => "JsonUserSettingsProvider";

        public override void Initialize(string name, NameValueCollection config)
        {
            base.Initialize(Name, config);
            validSerializations = new List<SettingsSerializeAs>() { SettingsSerializeAs.Xml, SettingsSerializeAs.String };
        }

        public override SettingsPropertyValueCollection GetPropertyValues(SettingsContext context,
            SettingsPropertyCollection properties)
        {
            var values = new SettingsPropertyValueCollection();

            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile));

            bool readable = TryRead(SettingsFile, out JObject settingsJson);
            if (hadSettingsBeforeThisLaunch == null) hadSettingsBeforeThisLaunch = readable;

            foreach (SettingsProperty property in properties)
            {
                bool isUserSetting =
                    property.Attributes[typeof(UserScopedSettingAttribute)] is UserScopedSettingAttribute;
                if (!isUserSetting)
                {
                    throw new ConfigurationErrorsException("Application scoped properties aren't supported");
                }

                string propertyName = property.Name;
                var value = new SettingsPropertyValue(property) {IsDirty = false};

                JToken settingToken = settingsJson[propertyName];
                if (settingToken != null)
                {
                    if (!validSerializations.Contains(value.Property.SerializeAs))
                    {
                        throw new ConfigurationErrorsException(
                            "Propeties with serialization other than String or XML aren't supported");
                    }

                    value.SerializedValue = settingToken.ToString();
                }
                else
                {
                    value.SerializedValue = property.DefaultValue;
                }

                values.Add(value);
            }

            return values;
        }

        public override void SetPropertyValues(SettingsContext context, SettingsPropertyValueCollection values)
        {
            var settingsJson = new JObject();

            foreach (SettingsPropertyValue value in values)
            {
                bool isUserSetting =
                    value.Property.Attributes[typeof(UserScopedSettingAttribute)] is UserScopedSettingAttribute;

                if (!isUserSetting)
                {
                    throw new ConfigurationErrorsException("Application scoped properties aren't supported");
                }

                if (!validSerializations.Contains(value.Property.SerializeAs))
                {
                    throw new ConfigurationErrorsException(
                        "Propeties with serialization other than String or XML aren't supported");
                }

                settingsJson[value.Name] = new JValue((string) value.SerializedValue);
            }

            File.WriteAllText(SettingsFile, JsonConvert.SerializeObject(settingsJson, Formatting.Indented));
        }
    }
}