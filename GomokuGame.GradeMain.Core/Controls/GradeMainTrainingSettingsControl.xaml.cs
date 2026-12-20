using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.Services;

namespace GomokuGame.GradeMainCore.Controls
{
    /// <summary>
    /// Общий контрол настроек ОБУЧЕНИЯ плагина GradeMain-режима.
    ///
    /// Настройки хранятся в JSON-файле плагина
    /// (<c>...\GomokuGame\[Имя плагина]\training.json</c>), который
    /// читает CLI-тренер по ключу <c>settings:&lt;путь&gt;</c>.
    /// Настройки разделены на секции: общие, градиентные алгоритмы
    /// (standard/opponent/league), лига (league) и генетика (genetic).
    /// Контрол показывает только секции выбранного алгоритма обучения
    /// (<see cref="ApplyAlgorithm"/>); режимные поля (Discount, веса
    /// атаки/защиты) — только у плагинов, которым они нужны.
    /// Контрол сохраняет файл при каждом изменении поля и проверяет
    /// значения через <see cref="TrainingPluginSettingsValidator"/>.
    /// </summary>
    public partial class GradeMainTrainingSettingsControl : UserControl, IPluginSettingsControl
    {
        private readonly string _settingsPath;
        private TrainingPluginSettings _settings = new();
        private string _algorithm = "standard";
        private bool _loading;

        public string SettingsPath => _settingsPath;

        public GradeMainTrainingSettingsControl(
            string pluginName,
            bool showDiscount,
            bool showAttackDefense)
        {
            _settingsPath = PluginNetworkStore.TrainingSettingsPath(pluginName);
            InitializeComponent();

            ApplyModeVisibility(showDiscount, showAttackDefense);

            _loading = true;
            _settings = Load();
            FillFields();
            _loading = false;

            ApplyAlgorithm(_algorithm);

            // Сохранение по любому изменению поля.
            foreach (var box in AllTextBoxes())
                box.TextChanged += OnFieldChanged;
            AutoDecayCheck.Checked += OnFieldChanged;
            AutoDecayCheck.Unchecked += OnFieldChanged;
            ShowDemoCheck.Checked += OnFieldChanged;
            ShowDemoCheck.Unchecked += OnFieldChanged;
        }

        /// <summary>
        /// Показать только секции настроек выбранного алгоритма обучения:
        /// standard/opponent/league — градиентные (league ещё и лигу),
        /// genetic — генетику. Общие поля видны всегда.
        /// </summary>
        public void ApplyAlgorithm(string algorithm)
        {
            _algorithm = algorithm ?? "";
            bool genetic = string.Equals(_algorithm, "genetic", StringComparison.OrdinalIgnoreCase);
            bool league = string.Equals(_algorithm, "league", StringComparison.OrdinalIgnoreCase);

            GradientSection.Visibility = genetic ? Visibility.Collapsed : Visibility.Visible;
            LeagueSection.Visibility = league ? Visibility.Visible : Visibility.Collapsed;
            GeneticSection.Visibility = genetic ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ApplyModeVisibility(bool showDiscount, bool showAttackDefense)
        {
            var discountVisibility = showDiscount ? Visibility.Visible : Visibility.Collapsed;
            DiscountLabel.Visibility = discountVisibility;
            DiscountBox.Visibility = discountVisibility;

            var attackDefenseVisibility = showAttackDefense ? Visibility.Visible : Visibility.Collapsed;
            AttackLabel.Visibility = attackDefenseVisibility;
            AttackBox.Visibility = attackDefenseVisibility;
            DefenseLabel.Visibility = attackDefenseVisibility;
            DefenseBox.Visibility = attackDefenseVisibility;
        }

        private IEnumerable<TextBox> AllTextBoxes()
        {
            yield return SeedBox;
            yield return ChunkBox;
            yield return SaveNameBox;
            yield return TopologyBox;
            yield return LrBox;
            yield return DiscountBox;
            yield return AttackBox;
            yield return DefenseBox;
            yield return EpsilonBox;
            yield return DecayBox;
            yield return DecayTargetBox;
            yield return GamesBox;
            yield return WarmupBox;
            yield return SnapshotBox;
            yield return PopulationBox;
            yield return EliteBox;
            yield return MutationSigmaBox;
            yield return GamesPerPairBox;
            yield return CyclesBox;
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
            var common = _settings.Common;
            var gradient = _settings.Gradient;
            var league = _settings.League;
            var genetic = _settings.Genetic;

            SeedBox.Text = common.Seed.ToString(ci);
            ChunkBox.Text = common.Chunk.ToString(ci);
            SaveNameBox.Text = common.SaveName;
            TopologyBox.Text = common.Topology;

            LrBox.Text = gradient.LearningRate.ToString(ci);
            DiscountBox.Text = gradient.Discount.ToString(ci);
            AttackBox.Text = gradient.AttackWeight.ToString(ci);
            DefenseBox.Text = gradient.DefenseWeight.ToString(ci);
            EpsilonBox.Text = gradient.Epsilon.ToString(ci);

            AutoDecayCheck.IsChecked = !gradient.DecayExplicit;
            DecayBox.Text = gradient.Decay.ToString(ci);
            DecayTargetBox.Text = gradient.DecayTargetFraction.ToString(ci);

            GamesBox.Text = gradient.Games.ToString(ci);
            ShowDemoCheck.IsChecked = gradient.ShowDemo;

            WarmupBox.Text = league.Warmup.ToString(ci);
            SnapshotBox.Text = league.SnapshotEvery.ToString(ci);

            PopulationBox.Text = genetic.Population.ToString(ci);
            EliteBox.Text = genetic.EliteCount.ToString(ci);
            MutationSigmaBox.Text = genetic.MutationSigma.ToString(ci);
            GamesPerPairBox.Text = genetic.GamesPerPair.ToString(ci);
            CyclesBox.Text = genetic.Cycles.ToString(ci);
        }

        // --- Чтение полей в настройки ---

        private void ReadFields(bool collectErrors, List<string>? errors)
        {
            var ci = CultureInfo.InvariantCulture;
            var common = _settings.Common;
            var gradient = _settings.Gradient;
            var league = _settings.League;
            var genetic = _settings.Genetic;

            common.Seed = ReadInt(SeedBox, "Seed", common.Seed, collectErrors, errors);
            common.Chunk = ReadInt(ChunkBox, "Chunk", common.Chunk, collectErrors, errors);
            common.SaveName = SaveNameBox.Text;
            common.Topology = TopologyBox.Text;

            gradient.LearningRate = ReadDouble(LrBox, "LR", gradient.LearningRate, collectErrors, errors, ci);
            gradient.Discount = ReadDouble(DiscountBox, "Discount", gradient.Discount, collectErrors, errors, ci);
            gradient.AttackWeight = ReadDouble(AttackBox, "Вес атаки", gradient.AttackWeight, collectErrors, errors, ci);
            gradient.DefenseWeight = ReadDouble(DefenseBox, "Вес защиты", gradient.DefenseWeight, collectErrors, errors, ci);
            gradient.Epsilon = ReadDouble(EpsilonBox, "Epsilon", gradient.Epsilon, collectErrors, errors, ci);

            gradient.DecayExplicit = AutoDecayCheck.IsChecked != true;
            gradient.Decay = ReadDouble(DecayBox, "Decay", gradient.Decay, collectErrors, errors, ci);
            gradient.DecayTargetFraction = ReadDouble(DecayTargetBox, "Доля партий", gradient.DecayTargetFraction, collectErrors, errors, ci);

            gradient.Games = ReadInt(GamesBox, "Партий", gradient.Games, collectErrors, errors);
            gradient.ShowDemo = ShowDemoCheck.IsChecked == true;

            league.Warmup = ReadInt(WarmupBox, "WarmUp", league.Warmup, collectErrors, errors);
            league.SnapshotEvery = ReadInt(SnapshotBox, "Snapshot", league.SnapshotEvery, collectErrors, errors);

            genetic.Population = ReadInt(PopulationBox, "Популяция", genetic.Population, collectErrors, errors);
            genetic.EliteCount = ReadInt(EliteBox, "Элита", genetic.EliteCount, collectErrors, errors);
            genetic.MutationSigma = ReadDouble(MutationSigmaBox, "Мутация σ", genetic.MutationSigma, collectErrors, errors, ci);
            genetic.GamesPerPair = ReadInt(GamesPerPairBox, "Пар на пару", genetic.GamesPerPair, collectErrors, errors);
            genetic.Cycles = ReadInt(CyclesBox, "Циклов", genetic.Cycles, collectErrors, errors);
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
            errors.AddRange(TrainingPluginSettingsValidator.Validate(_settings, _algorithm));
            return errors;
        }
    }
}
