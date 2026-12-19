using System;
using System.IO;
using System.Text.Json;
using System.Windows.Controls;
using GomokuGame.AI.Plugins;
using GomokuGame.Services;

namespace GomokuGame.Plugins.GradeMainNetwork.Controls
{
    /// <summary>
    /// Контрол игровых настроек плагина GradeMain: TTA.
    /// Настройки хранятся в JSON-файле плагина
    /// (<c>...\GomokuGame\GradeMainNetwork\settings.json</c>) и
    /// сохраняются при каждом изменении поля.
    /// </summary>
    public partial class GradeMainGameSettingsControl : UserControl, IPluginSettingsControl
    {
        private GradeMainGameSettings _settings = new();
        private bool _loading;

        public string SettingsPath =>
            PluginNetworkStore.SettingsPath(GradeMainNetworkDescriptor.PluginName);

        public GradeMainGameSettingsControl()
        {
            InitializeComponent();

            _loading = true;
            _settings = Load();
            RotatingCheck.IsChecked = _settings.UseRotatingEvaluation;
            _loading = false;

            RotatingCheck.Checked += OnChanged;
            RotatingCheck.Unchecked += OnChanged;
        }

        private void OnChanged(object sender, System.Windows.RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.UseRotatingEvaluation = RotatingCheck.IsChecked == true;
            Save();
        }

        private GradeMainGameSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var loaded = JsonSerializer.Deserialize<GradeMainGameSettings>(
                        File.ReadAllText(SettingsPath));
                    if (loaded != null) return loaded;
                }
            }
            catch
            {
                // Битый файл — берём значения по умолчанию.
            }

            return new GradeMainGameSettings();
        }

        public void Save()
        {
            try
            {
                var dir = Path.GetDirectoryName(SettingsPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                File.WriteAllText(SettingsPath,
                    JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // Сохранение настроек не должно ронять UI.
            }
        }
    }
}