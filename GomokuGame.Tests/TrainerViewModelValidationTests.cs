using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using GomokuGame.Services;
using GomokuGame.ViewModels;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Валидация входных данных TrainerViewModel: движок проверяет только
    /// общие параметры игры (поле, линия, пути) и выбор плагина обучения;
    /// настройки самого плагина проверяет контрол плагина
    /// (<see cref="IPluginSettingsControl.Validate"/>).
    ///
    /// Плагины подставляются фейковым дескриптором — тесты не зависят от
    /// Deploy\Plugins и не создают WPF-контролы.
    /// Класс не параллелится: создание VM пишет settings.json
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

        // --- Фейковые дескриптор и контрол настроек плагина ---

        private class FakeDescriptor : IGamePluginDescriptor
        {
            public virtual string Name { get; init; } = "FakeTrainer";
            public virtual bool HasNetworks => false;
            public bool SupportsTraining { get; init; } = true;
            public string? TrainingSettingsPath { get; init; } = "training.json";
            public Func<IPluginSettingsControl?>? ControlFactory { get; init; }
            public int ControlCreations { get; private set; }

            public virtual IReadOnlyList<string> GetAvailableNetworks() => Array.Empty<string>();
            public IGamePlugin CreatePlugin(string? networkName)
                => throw new NotSupportedException("Тестовому дескриптору не нужен плагин.");
            public IPluginSettingsControl? CreateTrainingSettingsControl()
            {
                ControlCreations++;
                return ControlFactory?.Invoke();
            }
        }

        private sealed class FakeControl : IPluginSettingsControl
        {
            public string SettingsPath { get; init; } = "training.json";
            public IReadOnlyList<string> Errors { get; set; } = Array.Empty<string>();
            public int SaveCalls { get; private set; }
            public List<string> AppliedAlgorithms { get; } = new();

            public void Save() => SaveCalls++;
            public IReadOnlyList<string> Validate() => Errors;
            public void ApplyAlgorithm(string algorithm) => AppliedAlgorithms.Add(algorithm);
        }

        /// <summary>Фейковый дескриптор с сетями (плагин-соперник с выбором сети).</summary>
        private class FakeNetworkDescriptor : FakeDescriptor
        {
            public override bool HasNetworks => true;
            public string[] Networks { get; set; } = Array.Empty<string>();

            public override IReadOnlyList<string> GetAvailableNetworks() => Networks;
        }

        /// <summary>VM с фейковым обучаемым плагином и пустой сохранённой командой.</summary>
        private static (TrainerViewModel Vm, FakeDescriptor Descriptor, FakeControl Control) CreateViewModel()
        {
            var control = new FakeControl();
            var descriptor = new FakeDescriptor { ControlFactory = () => control };
            var vm = new TrainerViewModel(new GameSettings { TrainerCommand = "" }, new[] { descriptor });
            return (vm, descriptor, control);
        }

        private static void AssertNoErrors(IReadOnlyList<string> errors)
            => Assert.AreEqual(0, errors.Count, string.Join(" | ", errors));

        private static void AssertHasError(IReadOnlyList<string> errors, string fragment)
            => Assert.IsTrue(
                errors.Any(e => e.Contains(fragment)),
                $"Ожидалась ошибка с «{fragment}», получено: [{string.Join(" | ", errors)}]");

        [TestMethod]
        public void DefaultUiValues_ProduceNoErrors()
        {
            var (vm, _, _) = CreateViewModel();
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void BoardSize_OutOfRange_ProducesErrors()
        {
            var (vm, _, _) = CreateViewModel();
            vm.BoardWidth = 4;
            vm.BoardHeight = 31;

            var errors = vm.Validate();
            AssertHasError(errors, "Ширина поля");
            AssertHasError(errors, "Высота поля");
        }

        [TestMethod]
        public void WinLength_OutOfRange_ProducesError()
        {
            var (vm, _, _) = CreateViewModel(); // поле 9×9

            vm.WinLength = 2; // меньше 3
            AssertHasError(vm.Validate(), "Длина линии");

            vm.WinLength = 10; // больше min(9, 9)
            AssertHasError(vm.Validate(), "Длина линии");

            vm.WinLength = 9; // ровно min(9, 9) — допустимо
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void NoTrainingPlugin_ProducesError()
        {
            var vm = new TrainerViewModel(
                new GameSettings { TrainerCommand = "" },
                Array.Empty<IGamePluginDescriptor>());

            Assert.IsNull(vm.SelectedPlugin);
            AssertHasError(vm.Validate(), "Плагин обучения не выбран");
        }

        [TestMethod]
        public void NonTrainingPlugin_IsExcludedFromTrainingList_ButAvailableAsOpponent()
        {
            var bot = new FakeDescriptor { Name = "Bot", SupportsTraining = false };
            var trainer = new FakeDescriptor { Name = "Trainer", SupportsTraining = true };

            var vm = new TrainerViewModel(
                new GameSettings { TrainerCommand = "" },
                new[] { bot, trainer });

            Assert.AreEqual(1, vm.TrainingPlugins.Count);
            Assert.AreEqual("Trainer", vm.SelectedPlugin?.Name);

            // Соперником может быть любой плагин, включая правилового бота.
            Assert.AreEqual(2, vm.OpponentPlugins.Count);
            vm.SelectedOpponentPlugin = vm.OpponentPlugins[0];
            Assert.AreEqual("Bot", vm.SelectedOpponentPlugin?.Name);
        }

        [TestMethod]
        public void OpponentAlgorithm_CommandAndValidation()
        {
            var settings = new GameSettings { TrainerCommand = "" };
            var vm = new TrainerViewModel(settings, new[] { new FakeDescriptor() });

            vm.Algorithm = "opponent";

            // Соперник выбран по умолчанию — первый из списка плагинов.
            Assert.AreEqual("FakeTrainer", vm.SelectedOpponentPlugin?.Name);
            Assert.IsTrue(vm.IsOpponentAlgorithm);
            Assert.IsTrue(vm.CommandPreview.Contains("algorithm:opponent"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("opponent:FakeTrainer"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("side:X"), vm.CommandPreview);
            AssertNoErrors(vm.Validate());

            // Выбор другой стороны и сохранение настроек соперника.
            vm.LearnerSide = "O";
            Assert.IsTrue(vm.CommandPreview.Contains("side:O"), vm.CommandPreview);
            Assert.AreEqual("O", settings.TrainerLearnerSide);
        }

        [TestMethod]
        public void OpponentAlgorithm_MissingOpponent_ProducesError()
        {
            var vm = new TrainerViewModel(
                new GameSettings { TrainerCommand = "" },
                new[] { new FakeDescriptor() });

            vm.Algorithm = "opponent";
            vm.SelectedOpponentPlugin = null;

            AssertHasError(vm.Validate(), "Соперник не выбран");
        }

        [TestMethod]
        public void OpponentSettings_AreRestoredFromSettings()
        {
            var bot = new FakeDescriptor { Name = "Bot", SupportsTraining = false };
            var settings = new GameSettings
            {
                TrainerCommand = "",
                TrainerAlgorithm = "opponent",
                TrainerOpponentPlugin = "Bot",
                TrainerOpponentNetwork = "net1",
                TrainerLearnerSide = "O"
            };
            var vm = new TrainerViewModel(settings, new[] { bot });

            Assert.AreEqual("opponent", vm.Algorithm);
            Assert.AreEqual("Bot", vm.SelectedOpponentPlugin?.Name);
            Assert.AreEqual("net1", vm.SelectedOpponentNetwork);
            Assert.AreEqual("O", vm.LearnerSide);
            Assert.IsTrue(vm.CommandPreview.Contains("opponent:Bot"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("side:O"), vm.CommandPreview);
            // У плагина-бота нет сетей — ключ opponentnetwork: не отправляется.
            Assert.IsFalse(vm.CommandPreview.Contains("opponentnetwork:"), vm.CommandPreview);
        }

        [TestMethod]
        public void OpponentNetwork_UnknownOrMissing_ProducesError()
        {
            var networkDescriptor = new FakeNetworkDescriptor { Name = "NetPlugin" };
            var vm = new TrainerViewModel(
                new GameSettings { TrainerCommand = "" },
                new[] { networkDescriptor });

            vm.Algorithm = "opponent";
            vm.SelectedOpponentPlugin = vm.OpponentPlugins.First(p => p.Name == "NetPlugin");

            // Сетей у плагина нет — ошибка.
            AssertHasError(vm.Validate(), "нет сетей");

            // Сеть появилась, но выбранная — не из списка.
            networkDescriptor.Networks = new[] { "default" };
            vm.SelectedOpponentNetwork = "net1";
            AssertHasError(vm.Validate(), "не найдена");

            // Выбрана существующая сеть — ошибок нет.
            vm.SelectedOpponentNetwork = "default";
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void PluginControlErrors_AreIncludedInValidate()
        {
            var (vm, _, control) = CreateViewModel();

            control.Errors = new[] { "Epsilon: 2 — допустимо от 0 до 1." };
            AssertHasError(vm.Validate(), "Epsilon");

            control.Errors = Array.Empty<string>();
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void UnknownAlgorithmOrCorrection_ProducesError()
        {
            var settings = new GameSettings
            {
                TrainerCommand = "",
                TrainerAlgorithm = "nonsense",
                TrainerCorrection = "BROKEN"
            };
            var vm = new TrainerViewModel(settings, new[] { new FakeDescriptor() });

            var errors = vm.Validate();
            AssertHasError(errors, "Алгоритм");
            AssertHasError(errors, "Коррекция");
        }

        [TestMethod]
        public void MissingTrainingSettingsPath_ProducesError()
        {
            var descriptor = new FakeDescriptor { TrainingSettingsPath = null };
            var vm = new TrainerViewModel(
                new GameSettings { TrainerCommand = "" },
                new[] { descriptor });

            AssertHasError(vm.Validate(), "не указал файл настроек обучения");
        }

        [TestMethod]
        public void InvalidConsoleLogPath_ProducesError()
        {
            var (vm, _, _) = CreateViewModel();

            vm.ConsoleLogPath = "log\0.txt"; // NUL в пути — ArgumentException
            AssertHasError(vm.Validate(), "Лог консоли");

            vm.ConsoleLogPath = "";
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void CommandPreview_UsesSettingsJsonPath()
        {
            var (vm, _, _) = CreateViewModel();

            Assert.IsTrue(vm.CommandPreview.Contains("train"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("settings:training.json"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("plugin:"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("width:9"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("height:9"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("win:5"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("algorithm:standard"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("correction:FULL"), vm.CommandPreview);
        }

        [TestMethod]
        public void AlgorithmAndCorrection_AreTrainerSettings_InCommand()
        {
            var settings = new GameSettings { TrainerCommand = "" };
            var descriptor = new FakeDescriptor();
            var vm = new TrainerViewModel(settings, new[] { descriptor });

            vm.Algorithm = "genetic";
            vm.Correction = "ONCE";

            Assert.IsTrue(vm.CommandPreview.Contains("algorithm:genetic"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("correction:ONCE"), vm.CommandPreview);
            Assert.AreEqual("genetic", settings.TrainerAlgorithm);
            Assert.AreEqual("ONCE", settings.TrainerCorrection);
            AssertNoErrors(vm.Validate());
        }

        [TestMethod]
        public void AlgorithmAndCorrection_AreRestoredFromSettings()
        {
            var settings = new GameSettings
            {
                TrainerCommand = "",
                TrainerAlgorithm = "league",
                TrainerCorrection = "OFF"
            };
            var vm = new TrainerViewModel(settings, new[] { new FakeDescriptor() });

            Assert.AreEqual("league", vm.Algorithm);
            Assert.AreEqual("OFF", vm.Correction);
            Assert.IsTrue(vm.CommandPreview.Contains("algorithm:league"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("correction:OFF"), vm.CommandPreview);
        }

        [TestMethod]
        public void Correction_FollowsAlgorithm_OpponentDefaultsToOff()
        {
            var (vm, _, _) = CreateViewModel();
            Assert.AreEqual("FULL", vm.Correction, "Дефолт коррекции для standard — FULL");

            vm.Algorithm = "opponent";

            Assert.AreEqual("OFF", vm.Correction,
                "Против оппонента коррекция по умолчанию OFF (как в CLI-тренере)");
            Assert.IsTrue(vm.CommandPreview.Contains("algorithm:opponent"), vm.CommandPreview);
            Assert.IsTrue(vm.CommandPreview.Contains("correction:OFF"), vm.CommandPreview);

            // Обратный переход: коррекция возвращается к дефолту standard.
            vm.Algorithm = "standard";
            Assert.AreEqual("FULL", vm.Correction);
            Assert.IsTrue(vm.CommandPreview.Contains("correction:FULL"), vm.CommandPreview);
        }

        [TestMethod]
        public void Correction_ExplicitChoice_KeptWhenAlgorithmChanges()
        {
            var settings = new GameSettings { TrainerCommand = "", TrainerCorrection = "ALL" };
            var vm = new TrainerViewModel(settings, new[] { new FakeDescriptor() });

            vm.Algorithm = "opponent";

            Assert.AreEqual("ALL", vm.Correction,
                "Явный выбор коррекции пользователя не переопределяется дефолтом алгоритма");
        }

        [TestMethod]
        public void Algorithm_IsAppliedToSettingsControl_OnCreateAndChange()
        {
            var settings = new GameSettings { TrainerCommand = "", TrainerAlgorithm = "league" };
            var control = new FakeControl();
            var descriptor = new FakeDescriptor { ControlFactory = () => control };
            var vm = new TrainerViewModel(settings, new[] { descriptor });

            // При создании VM контрол получает текущий алгоритм.
            Assert.AreEqual("league", control.AppliedAlgorithms[0],
                "контрол настроек получает алгоритм при создании");

            vm.Algorithm = "genetic";
            Assert.AreEqual("genetic", control.AppliedAlgorithms[^1],
                "смена алгоритма сообщается контролу настроек");
        }

        [TestMethod]
        public void PluginChange_CreatesNewControl_AndPersistsSelection()
        {
            var controlA = new FakeControl();
            var controlB = new FakeControl();
            var descriptorA = new FakeDescriptor
            {
                Name = "PluginA",
                TrainingSettingsPath = "a.json",
                ControlFactory = () => controlA
            };
            var descriptorB = new FakeDescriptor
            {
                Name = "PluginB",
                TrainingSettingsPath = "b.json",
                ControlFactory = () => controlB
            };

            var settings = new GameSettings { TrainerCommand = "" };
            var vm = new TrainerViewModel(settings, new[] { descriptorA, descriptorB });

            Assert.AreSame(controlA, vm.TrainingSettingsControl);
            Assert.IsTrue(vm.CommandPreview.Contains("settings:a.json"), vm.CommandPreview);

            vm.SelectedPlugin = vm.TrainingPlugins[1];

            Assert.AreSame(controlB, vm.TrainingSettingsControl);
            Assert.IsTrue(vm.CommandPreview.Contains("settings:b.json"), vm.CommandPreview);
            Assert.AreEqual("PluginB", settings.TrainerPluginName);
            Assert.AreEqual("standard", controlB.AppliedAlgorithms[0],
                "новый контрол получает текущий алгоритм");
        }

        [TestMethod]
        public void SavedPluginSelection_IsRestored()
        {
            var descriptorA = new FakeDescriptor { Name = "PluginA", TrainingSettingsPath = "a.json" };
            var descriptorB = new FakeDescriptor { Name = "PluginB", TrainingSettingsPath = "b.json" };

            var vm = new TrainerViewModel(
                new GameSettings { TrainerCommand = "", TrainerPluginName = "PluginB" },
                new[] { descriptorA, descriptorB });

            Assert.AreEqual("PluginB", vm.SelectedPlugin?.Name);
        }
    }
}