using GomokuGame.AI.Training;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Валидация JSON-настроек обучения плагина (TrainingPluginSettings).
    /// Раньше эти проверки были у TrainerViewModel; теперь настройки
    /// обучения принадлежат плагину, и их проверяет контрол плагина
    /// через TrainingPluginSettingsValidator.
    ///
    /// Настройки разделены на секции: общие (Common), градиентные
    /// алгоритмы (Gradient), лига (League) и генетика (Genetic);
    /// алгоритмо-специфичные секции проверяются только для выбранного
    /// алгоритма обучения.
    /// </summary>
    [TestClass]
    public class TrainingPluginSettingsValidatorTests
    {
        private static void AssertNoErrors(IReadOnlyList<string> errors)
            => Assert.AreEqual(0, errors.Count, string.Join(" | ", errors));

        private static void AssertHasError(IReadOnlyList<string> errors, string fragment)
            => Assert.IsTrue(
                errors.Any(e => e.Contains(fragment)),
                $"Ожидалась ошибка с «{fragment}», получено: [{string.Join(" | ", errors)}]");

        private static void AssertNoError(IReadOnlyList<string> errors, string fragment)
            => Assert.IsFalse(
                errors.Any(e => e.Contains(fragment)),
                $"Не ожидалась ошибка с «{fragment}», получено: [{string.Join(" | ", errors)}]");

        [TestMethod]
        public void Defaults_ProduceNoErrors()
        {
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(new TrainingPluginSettings()));
            foreach (string algorithm in new[] { "standard", "opponent", "league", "genetic" })
                AssertNoErrors(TrainingPluginSettingsValidator.Validate(
                    new TrainingPluginSettings(), algorithm));
        }

        [TestMethod]
        public void SaveName_WithInvalidFileNameChars_ProducesError()
        {
            var s = new TrainingPluginSettings();
            s.Common.SaveName = "net*work";
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Имя сети");

            s.Common.SaveName = "network_genetic";
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));

            // Служебные имена файлов плагина (settings/training) — не имена сетей.
            // Текст ошибки задаёт PluginNetworkStore.TryValidateName: «служебным именем».
            s.Common.SaveName = "settings";
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "служебным именем");
            s.Common.SaveName = "training";
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "служебным именем");
        }

        [TestMethod]
        public void Topology_IsParsedBeforeLaunch()
        {
            var s = new TrainingPluginSettings();
            s.Common.Topology = "{324,64,1}"; // нет [подписей](обработчика)
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Топология");

            s.Common.Topology = "{324,64,1}[Grade](Оценка позиции)";
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));

            s.Common.Topology = ""; // пустая = дефолт тренера
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void Chunk_MustBePositive()
        {
            var s = new TrainingPluginSettings();
            s.Common.Chunk = 0;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Chunk");
        }

        [TestMethod]
        public void Games_Negative_ProducesError_ZeroIsInfinite()
        {
            var s = new TrainingPluginSettings();
            s.Gradient.Games = -1;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Партий");

            s.Gradient.Games = 0; // games:0 — бесконечное обучение
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void Epsilon_MustBeFiniteUnitInterval()
        {
            var s = new TrainingPluginSettings();

            s.Gradient.Epsilon = 1.5;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Epsilon");

            s.Gradient.Epsilon = double.NaN;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Epsilon");

            s.Gradient.Epsilon = 0.5;
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void LearningRate_MustBePositiveAndFinite()
        {
            var s = new TrainingPluginSettings();

            s.Gradient.LearningRate = 0;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "LR");

            s.Gradient.LearningRate = -0.1;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "LR");

            s.Gradient.LearningRate = 0.001;
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void Decay_ManualAndAuto_TriggersValidation()
        {
            var s = new TrainingPluginSettings();

            // Ручной режим (DecayExplicit = true по умолчанию).
            s.Gradient.Decay = 0;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Decay");
            s.Gradient.Decay = 0.9995;
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));

            // Авто-режим: decay не отправляется, важен decayTarget.
            s.Gradient.DecayExplicit = false;
            s.Gradient.DecayTargetFraction = 0;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "decayTarget");
            s.Gradient.DecayTargetFraction = 0.85;
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void Genetic_RequiresCoherentParameters()
        {
            // Без алгоритма (или с genetic) секция генетики проверяется.
            var s = new TrainingPluginSettings
            {
                Genetic =
                {
                    Population = 1,      // турниру нужно минимум 2 особи
                    EliteCount = 4,      // больше популяции
                    GamesPerPair = 0
                }
            };

            var errors = TrainingPluginSettingsValidator.Validate(s);
            AssertHasError(errors, "Популяция");
            AssertHasError(errors, "Элита");
            AssertHasError(errors, "Пар на пару");

            s.Genetic.Population = 8;
            s.Genetic.EliteCount = 4;
            s.Genetic.GamesPerPair = 100;
            s.Genetic.Cycles = 0; // 0 = бесконечно
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void League_RequiresPositiveWarmupAndSnapshot()
        {
            var s = new TrainingPluginSettings
            {
                League =
                {
                    Warmup = -1,
                    SnapshotEvery = 0
                }
            };

            var errors = TrainingPluginSettingsValidator.Validate(s);
            AssertHasError(errors, "WarmUp");
            AssertHasError(errors, "Snapshot");

            s.League.Warmup = 500;
            s.League.SnapshotEvery = 100;
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void AlgorithmSpecific_Sections_AreValidated_Only_For_SelectedAlgorithm()
        {
            var s = new TrainingPluginSettings();
            s.Gradient.LearningRate = 0;   // ошибка только градиентных алгоритмов
            s.League.SnapshotEvery = 0;    // ошибка только лиги
            s.Genetic.Population = 1;      // ошибка только генетики

            // standard / opponent: только градиентные настройки.
            foreach (string algorithm in new[] { "standard", "opponent" })
            {
                var errors = TrainingPluginSettingsValidator.Validate(s, algorithm);
                AssertHasError(errors, "LR");
                AssertNoError(errors, "Snapshot");
                AssertNoError(errors, "Популяция");
            }

            // league: градиентные + лига, без генетики.
            var league = TrainingPluginSettingsValidator.Validate(s, "league");
            AssertHasError(league, "LR");
            AssertHasError(league, "Snapshot");
            AssertNoError(league, "Популяция");

            // genetic: только генетика.
            var genetic = TrainingPluginSettingsValidator.Validate(s, "genetic");
            AssertHasError(genetic, "Популяция");
            AssertNoError(genetic, "LR");
            AssertNoError(genetic, "Snapshot");

            // Без алгоритма (или неизвестный) — проверяются все секции.
            foreach (string? algorithm in new[] { null, "", "nonsense" })
            {
                var all = TrainingPluginSettingsValidator.Validate(s, algorithm);
                AssertHasError(all, "LR");
                AssertHasError(all, "Snapshot");
                AssertHasError(all, "Популяция");
            }
        }

        [TestMethod]
        public void Common_Section_IsValidated_For_EveryAlgorithm()
        {
            var s = new TrainingPluginSettings();
            s.Common.Chunk = 0;
            s.Common.Topology = "{324,64,1}";

            foreach (string algorithm in new[] { "standard", "opponent", "league", "genetic" })
            {
                var errors = TrainingPluginSettingsValidator.Validate(s, algorithm);
                AssertHasError(errors, "Chunk");
                AssertHasError(errors, "Топология");
            }
        }
    }
}
