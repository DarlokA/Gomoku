using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows.Controls;
using GomokuGame.AI.Plugins;
using GomokuGame.Services;

namespace GomokuGame.Plugins.ThreatBlockBot.Controls
{
    /// <summary>
    /// Контрол игровых настроек бота ThreatBlockBot: вес обороны.
    /// Настройки хранятся в JSON-файле плагина
    /// (<c>...\GomokuGame\ThreatBlockBot\settings.json</c>) и сохраняются
    /// при каждом изменении поля.
    /// </summary>
    public partial class BotGameSettingsControl : UserControl, IPluginSettingsControl
    {
        private BotGameSettings _settings = new();
        private bool _loading;

        public string SettingsPath =>
            PluginNetworkStore.SettingsPath(ThreatBlockBotDescriptor.PluginName);

        public BotGameSettingsControl()
        {
            InitializeComponent();

            _loading = true;
            _settings = Load();
            DefenseWeightBox.Text = _settings.DefenseWeight.ToString(CultureInfo.InvariantCulture);
            _loading = false;

            DefenseWeightBox.TextChanged += OnChanged;
        }

        private void OnChanged(object sender, TextChangedEventArgs e)
        {
            if (_loading) return;
            if (double.TryParse(DefenseWeightBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double value)
                && double.IsFinite(value) && value >= 0)
            {
                _settings.DefenseWeight = value;
                Save();
            }
        }

        private BotGameSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var loaded = JsonSerializer.Deserialize<BotGameSettings>(
                        File.ReadAllText(SettingsPath));
                    if (loaded != null) return loaded;
                }
            }
            catch
            {
                // Битый файл — значения по умолчанию.
            }

            return new BotGameSettings();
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

        public IReadOnlyList<string> Validate()
        {
            var errors = new List<string>();
            if (!double.TryParse(DefenseWeightBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double value)
                || !double.IsFinite(value) || value < 0)
            {
                errors.Add($"Вес обороны: «{DefenseWeightBox.Text}» — нужно неотрицательное число.");
            }
            return errors;
        }
    }
}