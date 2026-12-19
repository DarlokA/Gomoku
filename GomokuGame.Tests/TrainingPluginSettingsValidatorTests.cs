using GomokuGame.AI.Training;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Валидация JSON-настроек обучения плагина (TrainingPluginSettings).
    /// Раньше эти проверки были у TrainerViewModel; теперь настройки
    /// обучения принадлежат плагину, и их проверяет контрол плагина
    /// через TrainingPluginSettingsValidator.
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

        [TestMethod]
        public void Defaults_ProduceNoErrors()
        {
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(new TrainingPluginSettings()));
        }

        [TestMethod]
        public void SaveName_WithInvalidFileNameChars_ProducesError()
        {
            var s = new TrainingPluginSettings { SaveName = "net*work" };
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Имя сети");

            s.SaveName = "network_genetic";
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));

            // Служебные имена файлов плагина (settings/training) — не имена сетей.
            s.SaveName = "settings";
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "служебное имя");
            s.SaveName = "training";
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "служебное имя");
        }

        [TestMethod]
        public void Topology_IsParsedBeforeLaunch()
        {
            var s = new TrainingPluginSettings { Topology = "{324,64,1}" }; // нет [подписей](обработчика)
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Топология");

            s.Topology = "{324,64,1}[Grade](Оценка позиции)";
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));

            s.Topology = ""; // пустая = дефолт тренера
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void Chunk_MustBePositive()
        {
            var s = new TrainingPluginSettings { Chunk = 0 };
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Chunk");
        }

        [TestMethod]
        public void Games_Negative_ProducesError_ZeroIsInfinite()
        {
            var s = new TrainingPluginSettings { Games = -1 };
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Партий");

            s.Games = 0; // games:0 — бесконечное обучение
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void Epsilon_MustBeFiniteUnitInterval()
        {
            var s = new TrainingPluginSettings();

            s.Epsilon = 1.5;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Epsilon");

            s.Epsilon = double.NaN;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Epsilon");

            s.Epsilon = 0.5;
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void LearningRate_MustBePositiveAndFinite()
        {
            var s = new TrainingPluginSettings();

            s.LearningRate = 0;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "LR");

            s.LearningRate = -0.1;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "LR");

            s.LearningRate = 0.001;
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void Decay_ManualAndAuto_TriggersValidation()
        {
            var s = new TrainingPluginSettings();

            // Ручной режим (DecayExplicit = true по умолчанию).
            s.Decay = 0;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "Decay");
            s.Decay = 0.9995;
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));

            // Авто-режим: decay не отправляется, важен decayTarget.
            s.DecayExplicit = false;
            s.DecayTargetFraction = 0;
            AssertHasError(TrainingPluginSettingsValidator.Validate(s), "decayTarget");
            s.DecayTargetFraction = 0.85;
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void Genetic_RequiresCoherentParameters()
        {
            // Алгоритм — настройка тренера, не плагина: JSON-поля генетики
            // валидируются всегда.
            var s = new TrainingPluginSettings
            {
                Population = 1,      // турниру нужно минимум 2 особи
                EliteCount = 4,      // больше популяции
                GamesPerPair = 0
            };

            var errors = TrainingPluginSettingsValidator.Validate(s);
            AssertHasError(errors, "Популяция");
            AssertHasError(errors, "Элита");
            AssertHasError(errors, "Пар на пару");

            s.Population = 8;
            s.EliteCount = 4;
            s.GamesPerPair = 100;
            s.Cycles = 0; // 0 = бесконечно
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }

        [TestMethod]
        public void League_RequiresPositiveWarmupAndSnapshot()
        {
            var s = new TrainingPluginSettings
            {
                Warmup = -1,
                SnapshotEvery = 0
            };

            var errors = TrainingPluginSettingsValidator.Validate(s);
            AssertHasError(errors, "WarmUp");
            AssertHasError(errors, "Snapshot");

            s.Warmup = 500;
            s.SnapshotEvery = 100;
            AssertNoErrors(TrainingPluginSettingsValidator.Validate(s));
        }
    }
}