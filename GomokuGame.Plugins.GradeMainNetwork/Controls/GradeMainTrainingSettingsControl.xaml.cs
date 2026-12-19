using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Controls;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.Services;

namespace GomokuGame.Plugins.GradeMainNetwork.Controls
{
    /// <summary>
    /// Контрол настроек ОБУЧЕНИЯ плагина GradeMain.
    ///
    /// Настройки хранятся в JSON-файле плагина
    /// (<c>...\GomokuGame\GradeMainNetwork\training.json</c>), который
    /// читает CLI-тренер по ключу <c>settings:&lt;путь&gt;</c>.
    /// Контрол сохраняет файл при каждом изменении поля и проверяет
    /// значения через <see cref="TrainingPluginSettingsValidator"/>.
    /// </summary>
    public partial class GradeMainTrainingSettingsControl : UserControl, IPluginSettingsControl
    {
        private TrainingPluginSettings _settings = new();
        private bool _loading;

        public string SettingsPath =>
            PluginNetworkStore.TrainingSettingsPath(GradeMainNetworkDescriptor.PluginName);

        public GradeMainTrainingSettingsControl()
        {
            InitializeComponent();

            _loading = true;
            _settings = Load();
            FillFields();
            _loading = false;

            // Сохранение по любому изменению поля.
            foreach (var box in AllTextBoxes())
                box.TextChanged += OnFieldChanged;
            foreach (var combo in AllCombos())
                combo.SelectionChanged += OnFieldChanged;
            AutoDecayCheck.Checked += OnFieldChanged;
            AutoDecayCheck.Unchecked += OnFieldChanged;
            ShowDemoCheck.Checked += OnFieldChanged;
            ShowDemoCheck.Unchecked += OnFieldChanged;
        }

        private IEnumerable<TextBox> AllTextBoxes()
        {
            yield return LrBox;
            yield return DiscountBox;
            yield return AttackWeightBox;
            yield return DefenseWeightBox;
            yield return EpsilonBox;
            yield return DecayBox;
            yield return DecayTargetBox;
            yield return SeedBox;
            yield return GamesBox;
            yield return ChunkBox;
            yield return SaveNameBox;
            yield return TopologyBox;
            yield return WarmupBox;
            yield return SnapshotBox;
            yield return PopulationBox;
            yield return EliteBox;
            yield return MutationSigmaBox;
            yield return GamesPerPairBox;
            yield return CyclesBox;
        }

        private IEnumerable<ComboBox> AllCombos()
        {
            yield return ModeBox;
        }

        private void OnFieldChanged(object? sender, EventArgs e)
        {
            if (_loading) return;
            ReadFields(collectErrors: false, null);
            Save();
        }

        // --- Загрузка/сохранение ---

        private TrainingPluginSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var loaded = JsonSerializer.Deserialize<TrainingPluginSettings>(
                        File.ReadAllText(SettingsPath));
                    if (loaded != null) return loaded;
                }
            }
            catch
            {
                // Битый файл — берём значения по умолчанию.
            }

            return new TrainingPluginSettings();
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

        // --- Заполнение полей из настроек ---

        private void FillFields()
        {
            var ci = CultureInfo.InvariantCulture;

            SelectCombo(ModeBox, _settings.Mode);

            LrBox.Text = _settings.LearningRate.ToString(ci);
            DiscountBox.Text = _settings.Discount.ToString(ci);
            AttackWeightBox.Text = _settings.AttackWeight.ToString(ci);
            DefenseWeightBox.Text = _settings.DefenseWeight.ToString(ci);
            EpsilonBox.Text = _settings.Epsilon.ToString(ci);

            AutoDecayCheck.IsChecked = !_settings.DecayExplicit;
            DecayBox.Text = _settings.Decay.ToString(ci);
            DecayTargetBox.Text = _settings.DecayTargetFraction.ToString(ci);

            SeedBox.Text = _settings.Seed.ToString(ci);
            GamesBox.Text = _settings.Games.ToString(ci);
            ChunkBox.Text = _settings.Chunk.ToString(ci);
            SaveNameBox.Text = _settings.SaveName;
            ShowDemoCheck.IsChecked = _settings.ShowDemo;
            TopologyBox.Text = _settings.Topology;

            WarmupBox.Text = _settings.Warmup.ToString(ci);
            SnapshotBox.Text = _settings.SnapshotEvery.ToString(ci);

            PopulationBox.Text = _settings.Population.ToString(ci);
            EliteBox.Text = _settings.EliteCount.ToString(ci);
            MutationSigmaBox.Text = _settings.MutationSigma.ToString(ci);
            GamesPerPairBox.Text = _settings.GamesPerPair.ToString(ci);
            CyclesBox.Text = _settings.Cycles.ToString(ci);
        }

        private static void SelectCombo(ComboBox box, string value)
        {
            var match = box.Items.OfType<ComboBoxItem>().FirstOrDefault(
                i => string.Equals(i.Content?.ToString(), value, StringComparison.OrdinalIgnoreCase));
            box.SelectedItem = match;
        }

        private static string GetCombo(ComboBox box, string fallback)
        {
            if (box.SelectedItem is ComboBoxItem item && item.Content != null)
                return item.Content.ToString() ?? fallback;
            return fallback;
        }

        // --- Чтение полей в настройки ---

        private void ReadFields(bool collectErrors, List<string>? errors)
        {
            var ci = CultureInfo.InvariantCulture;

            _settings.Mode = GetCombo(ModeBox, _settings.Mode);

            _settings.LearningRate = ReadDouble(LrBox, "LR", _settings.LearningRate, collectErrors, errors, ci);
            _settings.Discount = ReadDouble(DiscountBox, "Discount", _settings.Discount, collectErrors, errors, ci);
            _settings.AttackWeight = ReadDouble(AttackWeightBox, "Вес атаки", _settings.AttackWeight, collectErrors, errors, ci);
            _settings.DefenseWeight = ReadDouble(DefenseWeightBox, "Вес защиты", _settings.DefenseWeight, collectErrors, errors, ci);
            _settings.Epsilon = ReadDouble(EpsilonBox, "Epsilon", _settings.Epsilon, collectErrors, errors, ci);

            _settings.DecayExplicit = AutoDecayCheck.IsChecked != true;
            _settings.Decay = ReadDouble(DecayBox, "Decay", _settings.Decay, collectErrors, errors, ci);
            _settings.DecayTargetFraction = ReadDouble(DecayTargetBox, "Доля партий", _settings.DecayTargetFraction, collectErrors, errors, ci);

            _settings.Seed = ReadInt(SeedBox, "Seed", _settings.Seed, collectErrors, errors);
            _settings.Games = ReadInt(GamesBox, "Партий", _settings.Games, collectErrors, errors);
            _settings.Chunk = ReadInt(ChunkBox, "Chunk", _settings.Chunk, collectErrors, errors);
            _settings.SaveName = SaveNameBox.Text;
            _settings.ShowDemo = ShowDemoCheck.IsChecked == true;
            _settings.Topology = TopologyBox.Text;

            _settings.Warmup = ReadInt(WarmupBox, "WarmUp", _settings.Warmup, collectErrors, errors);
            _settings.SnapshotEvery = ReadInt(SnapshotBox, "Snapshot", _settings.SnapshotEvery, collectErrors, errors);

            _settings.Population = ReadInt(PopulationBox, "Популяция", _settings.Population, collectErrors, errors);
            _settings.EliteCount = ReadInt(EliteBox, "Элита", _settings.EliteCount, collectErrors, errors);
            _settings.MutationSigma = ReadDouble(MutationSigmaBox, "Мутация σ", _settings.MutationSigma, collectErrors, errors, ci);
            _settings.GamesPerPair = ReadInt(GamesPerPairBox, "Пар на пару", _settings.GamesPerPair, collectErrors, errors);
            _settings.Cycles = ReadInt(CyclesBox, "Циклов", _settings.Cycles, collectErrors, errors);
        }

        private static double ReadDouble(
            TextBox box, string name, double current,
            bool collectErrors, List<string>? errors, CultureInfo ci)
        {
            if (double.TryParse(box.Text, NumberStyles.Float, ci, out double value))
                return value;

            if (collectErrors) errors?.Add($"{name}: «{box.Text}» — не число.");
            return current;
        }

        private static int ReadInt(
            TextBox box, string name, int current,
            bool collectErrors, List<string>? errors)
        {
            if (int.TryParse(box.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                return value;

            if (collectErrors) errors?.Add($"{name}: «{box.Text}» — не целое число.");
            return current;
        }

        // --- IPluginSettingsControl ---

        public IReadOnlyList<string> Validate()
        {
            var errors = new List<string>();
            ReadFields(collectErrors: true, errors);
            errors.AddRange(TrainingPluginSettingsValidator.Validate(_settings));
            return errors;
        }
    }
}