using GomokuGame.Models;
using GomokuGame.Services;
using GomokuGame.ViewModels;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Валидация входных данных TrainerViewModel: Validate() отклоняет значения,
    /// которые сломали бы запуск (диапазоны, NaN, битая топология, несогласованная
    /// генетика), и принимает дефолты UI.
    /// Класс не параллелится: создание VM один раз пишет settings.json
    /// (побочка UpdatePreview → SaveCommandToSettings) — файл бэкапится
    /// в TestInitialize и восстанавливается в TestCleanup.
    /// </summary>
    [TestClass]
    [DoNotParallelize]
    public class TrainerViewModelValidationTests
    {
        private string? _settingsBackup;

        [TestInitialize]
        public void BackupSettingsFile()
        {
            string path = SettingsService.SettingsPath;
            _settingsBackup = File.Exists(path) ? File.ReadAllText(path) : null;
        }

        [TestCleanup]
        public void RestoreSettingsFile()
        {
            try
            {
                string path = SettingsService.SettingsPath;
                if (_settingsBackup != null)
                    File.WriteAllText(path, _settingsBackup);
                else if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Восстановление настроек не критично для результатов тестов.
            }
        }

        /// <summary>
        /// VM с дефолтами UI (train standard, 9×9) и пустой сохранённой командой,
        /// чтобы реальный settings.json не повлиял на поля VM.
        /// </summary>
        private static TrainerViewModel CreateViewModel()
            => new(new GameSettings { TrainerCommand = "" });

        private static void AssertNoErrors(IReadOnlyList<string> errors)
            => Assert.AreEqual(0, errors.Count, string.Join(" | ", errors));

        private static void AssertHasError(IReadOnlyList<string> errors, string fragment)
            => Assert.IsTrue(
                errors.Any(e => e.Contains(fragment)),
                $"Ожидалась ошибка с «{fragment}», получено: [{string.Join(" | ", errors)}]");

        [TestMethod]
        public void DefaultUiValues_ProduceNoErrors()
        {
            var vm = CreateViewModel();
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void BoardSize_OutOfRange_ProducesErrors()
        {
            var vm = CreateViewModel();
            vm.BoardWidth = 4;
            vm.BoardHeight = 31;

            var errors = vm.Validate();
            AssertHasError(errors, "Ширина поля");
            AssertHasError(errors, "Высота поля");
        }

        [TestMethod]
        public void WinLength_OutOfRange_ProducesError()
        {
            var vm = CreateViewModel(); // поле 9×9

            vm.WinLength = 2; // меньше 3
            AssertHasError(vm.Validate(), "Длина линии");

            vm.WinLength = 10; // больше min(9, 9)
            AssertHasError(vm.Validate(), "Длина линии");

            vm.WinLength = 9; // ровно min(9, 9) — допустимо
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void Match_RequiresPositiveGames()
        {
            var vm = CreateViewModel();
            vm.IsMatchMode = true;

            vm.Games = 0;
            AssertHasError(vm.Validate(), "Партий");

            vm.Games = 10;
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void Train_NonInfinite_RequiresPositiveGames()
        {
            var vm = CreateViewModel(); // train, «Бесконечное» выключено

            vm.Games = 0;
            AssertHasError(vm.Validate(), "Партий");

            vm.IsInfinite = true; // games:0 шлётся намеренно
            vm.Games = 0;
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void Epsilon_MustBeFiniteUnitInterval()
        {
            var vm = CreateViewModel();

            vm.Epsilon = 1.5;
            AssertHasError(vm.Validate(), "Epsilon");

            vm.Epsilon = double.NaN;
            AssertHasError(vm.Validate(), "Epsilon");

            vm.Epsilon = 0.5;
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void LearningRate_MustBePositiveAndFinite()
        {
            var vm = CreateViewModel();

            vm.LearningRate = 0;
            AssertHasError(vm.Validate(), "LR");

            vm.LearningRate = -0.1;
            AssertHasError(vm.Validate(), "LR");

            vm.LearningRate = 0.001;
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void Decay_ManualAndAuto_TriggersValidation()
        {
            var vm = CreateViewModel();

            // Ручной режим (авто выключен по умолчанию).
            vm.Decay = 0;
            AssertHasError(vm.Validate(), "Decay");
            vm.Decay = 0.9995;
            AssertNoErrors(vm.Validate());

            // Авто-режим: decay не отправляется, важен decayTarget.
            vm.UseAutoDecay = true;
            vm.DecayTarget = 0;
            AssertHasError(vm.Validate(), "decayTarget");
            vm.DecayTarget = 0.85;
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void Genetic_RequiresCoherentParameters()
        {
            var vm = CreateViewModel();
            vm.Algorithm = "genetic";

            vm.Population = 1;      // турниру нужно минимум 2 особи
            vm.EliteCount = 4;      // больше популяции
            vm.GamesPerPair = 0;

            var errors = vm.Validate();
            AssertHasError(errors, "Популяция");
            AssertHasError(errors, "Элита");
            AssertHasError(errors, "Пар на пару");

            vm.Population = 8;
            vm.EliteCount = 4;
            vm.GamesPerPair = 100;
            vm.Cycles = 0; // 0 = бесконечно
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void Genetic_IgnoresGradientOnlyFields()
        {
            // lr/epsilon/games для genetic не отправляются — их значения
            // не должны блокировать запуск.
            var vm = CreateViewModel();
            vm.Algorithm = "genetic";
            vm.LearningRate = -5;
            vm.Epsilon = 9;
            vm.Games = 0;

            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void Topology_IsParsedBeforeLaunch()
        {
            var vm = CreateViewModel();

            vm.Topology = "{324,64,1}"; // нет [подписей](обработчика)
            AssertHasError(vm.Validate(), "Топология");

            vm.Topology = "{324,64,1}[Grade](Оценка позиции)";
            AssertNoErrors(vm.Validate());

            vm.Topology = ""; // пустая = дефолт тренера
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void League_RequiresPositiveWarmupAndSnapshot()
        {
            var vm = CreateViewModel();
            vm.Algorithm = "league";

            vm.WarmupGames = -1;
            vm.SnapshotEvery = 0;

            var errors = vm.Validate();
            AssertHasError(errors, "WarmUp");
            AssertHasError(errors, "Snapshot");

            vm.WarmupGames = 500;
            vm.SnapshotEvery = 100;
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void MatchLog_RequiresValidEpsilon()
        {
            var vm = CreateViewModel();
            vm.IsMatchMode = true;
            vm.IsMatchLogMode = true;

            vm.MatchEpsilon = 2;
            AssertHasError(vm.Validate(), "Epsilon матча");

            vm.MatchEpsilon = 0.4;
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void SaveName_WithInvalidFileNameChars_ProducesError()
        {
            var vm = CreateViewModel();

            vm.SaveName = "net*work";
            AssertHasError(vm.Validate(), "Имя сети");

            vm.SaveName = "network_genetic";
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void InvalidConsoleLogPath_ProducesError()
        {
            var vm = CreateViewModel();

            vm.ConsoleLogPath = "log\0.txt"; // NUL в пути — ArgumentException
            AssertHasError(vm.Validate(), "Лог консоли");

            vm.ConsoleLogPath = "";
            AssertNoErrors(vm.Validate());
        }
    }
}
