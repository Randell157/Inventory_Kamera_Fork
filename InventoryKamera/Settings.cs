using System.Configuration;

namespace InventoryKamera.Properties
{


    [SettingsProvider(typeof(JsonUserSettingsProvider))]
    internal sealed partial class Settings
    {
        public Settings()
        {
            PropertyChanged += SettingChangedEventHandler;
        }

        private void SettingChangedEventHandler(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            Save();
        }
    }
}
