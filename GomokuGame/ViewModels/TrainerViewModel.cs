using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using GomokuGame.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Input;

namespace GomokuGame.ViewModels
{
    /// <summary>
    /// Окно обучения. Настройки плагина обучения — его собственные:
    /// плагин отдаёт контрол настроек (<see cref="IPluginSettingsControl"/>),
    /// который хранит их в JSON-файле плагина. В CLI-тренер уходит только
    /// путь к этому JSON (ключ <c>settings:</c>) и общие параметры игры
    /// (размер поля, длина линии) — движок про поля настроек плагина не знает.
    ///
    /// В списке — только плагины, поддерживающие обучение
    /// (<see cref="IGamePluginDescriptor.SupportsTraining"/> = true):
    /// правиловый бот туда не попадает.
    /// </summary>
    public class TrainerViewModel : ViewModelBase
    {
        private readonly GameSettings _settings;
        private readonly TrainerRunner _runner = new();

        // --- Путь к exe ---
        public string TrainerExePath
        {
            get => _settings.TrainerExePath;
            set
            {
                if (_settings.TrainerExePath == value) return;
                _settings.TrainerExePath = value;
                OnPropertyChanged();
                UpdatePreview();
                SettingsService.Save(_settings);
            }
        }

        // --- Общие параметры поля (единственное, что не принадлежит плагину) ---
        private int _boardWidth = 9;
        public int BoardWidth { get => _boardWidth; set { if (SetProperty(ref _boardWidth, value)) UpdatePreview(); } }

        private int _boardHeight = 9;
        public int BoardHeight { get => _boardHeight; set { if (SetProperty(ref _boardHeight, value)) UpdatePreview(); } }

        private int _winLength = 5;
        public int WinLength { get => _winLength; set { if (SetProperty(ref _winLength, value)) UpdatePreview(); } }

        // --- Настройки тренера (движка): алгоритм и режим коррекции ---
        // Это НЕ настройки плагина: выбор алгоритма и коррекции — общий для
        // тренера, поэтому передаётся ключами CLI algorithm: и correction:.

        /// <summary>Доступные алгоритмы обучения.</summary>
        public IReadOnlyList<string> Algorithms { get; } =
            new[] { "standard", "opponent", "league", "genetic" };

        /// <summary>Доступные режимы коррекции весов.</summary>
        public IReadOnlyList<string> Corrections { get; } =
            new[] { "FULL", "ONCE", "OFF", "ALL" };

        /// <summary>
        /// Режим коррекции по умолчанию для алгоритма. Согласовано с CLI-тренером
        /// (TrainingArgumentsParser): для opponent — OFF, для остальных — FULL.
        /// </summary>
        private static string DefaultCorrectionFor(string algorithm) =>
            string.Equals(algorithm, "opponent", StringComparison.OrdinalIgnoreCase) ? "OFF" : "FULL";

        /// <summary>Выбранный алгоритм обучения (сохраняется в настройках).</summary>
        public string Algorithm
        {
            get => _settings.TrainerAlgorithm;
            set
            {
                if (string.IsNullOrWhiteSpace(value) || _settings.TrainerAlgorithm == value) return;
                string previous = _settings.TrainerAlgorithm;
                _settings.TrainerAlgorithm = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsOpponentAlgorithm));

                // Коррекция следует за алгоритмом, пока пользователь её не менял:
                // если текущее значение равно дефолту прежнего алгоритма, ставим
                // дефолт нового (opponent → OFF, остальные → FULL).
                ApplyDefaultCorrectionIfUntouched(previous, value);

                // Контроль плагина показывает/проверяет настройки выбранного алгоритма.
                _trainingSettingsControl?.ApplyAlgorithm(value);
                UpdatePreview();
                SettingsService.Save(_settings);
            }
        }

        /// <summary>
        /// Если режим коррекции не менялся вручную (равен дефолту прежнего алгоритма)
        /// — переключает его на дефолт нового алгоритма. Явный выбор пользователя
        /// сохраняется.
        /// </summary>
        private void ApplyDefaultCorrectionIfUntouched(string previousAlgorithm, string newAlgorithm)
        {
            string previousDefault = DefaultCorrectionFor(previousAlgorithm);
            string newDefault = DefaultCorrectionFor(newAlgorithm);

            if (previousDefault == newDefault) return;
            if (!string.Equals(_settings.TrainerCorrection, previousDefault, StringComparison.OrdinalIgnoreCase))
                return;

            _settings.TrainerCorrection = newDefault;
            OnPropertyChanged(nameof(Correction));
        }

        /// <summary>Выбранный режим коррекции (сохраняется в настройках).</summary>
        public string Correction
        {
            get => _settings.TrainerCorrection;
            set
            {
                if (string.IsNullOrWhiteSpace(value) || _settings.TrainerCorrection == value) return;
                _settings.TrainerCorrection = value;
                OnPropertyChanged();
                UpdatePreview();
                SettingsService.Save(_settings);
            }
        }

        // --- Соперник (алгоритм opponent): плагин — бот или сеть другого плагина ---

        /// <summary>Все плагины — соперником может быть и бот без обучения.</summary>
        public IReadOnlyList<PluginChoiceItem> OpponentPlugins { get; }

        /// <summary>Выбранный плагин-соперник; при смене — обновляются списки сетей.</summary>
        public PluginChoiceItem? SelectedOpponentPlugin
        {
            get => _selectedOpponentPlugin;
            set
            {
                if (!SetProperty(ref _selectedOpponentPlugin, value)) return;

                _settings.TrainerOpponentPlugin = value?.Name ?? "";

                // Сеть, не принадлежащая новому плагину, сбрасывается.
                var networks = OpponentNetworks;
                if (!string.IsNullOrEmpty(_selectedOpponentNetwork)
                    && !networks.Contains(_selectedOpponentNetwork, StringComparer.OrdinalIgnoreCase))
                {
                    _selectedOpponentNetwork = "";
                    OnPropertyChanged(nameof(SelectedOpponentNetwork));
                }

                SettingsService.Save(_settings);

                // Игровые настройки соперника (например, вес обороны бота):
                // новый экземпляр контрола; контрол сам пишет settings.json плагина.
                OpponentGameSettingsControl = value?.Descriptor.CreateGameSettingsControl();
                OnPropertyChanged(nameof(HasOpponentGameSettingsControl));

                // Список сетей берётся у нового плагина.
                OnPropertyChanged(nameof(OpponentNetworks));
                OnPropertyChanged(nameof(HasOpponentNetworks));
                UpdatePreview();
            }
        }
        private PluginChoiceItem? _selectedOpponentPlugin;

        /// <summary>Сети выбранного плагина-соперника (пусто — у плагина нет сетей).</summary>
        public IReadOnlyList<string> OpponentNetworks =>
            _selectedOpponentPlugin?.Descriptor.GetAvailableNetworks()
            ?? Array.Empty<string>();

        /// <summary>Выбранный плагин-соперник работает с сетями — показывать выбор сети.</summary>
        public bool HasOpponentNetworks => _selectedOpponentPlugin?.HasNetworks == true;

        /// <summary>Выбранная сеть соперника (сохраняется в настройках).</summary>
        public string SelectedOpponentNetwork
        {
            get => _selectedOpponentNetwork;
            set
            {
                if (SetProperty(ref _selectedOpponentNetwork, value))
                {
                    _settings.TrainerOpponentNetwork = value ?? "";
                    SettingsService.Save(_settings);
                    UpdatePreview();
                }
            }
        }
        private string _selectedOpponentNetwork = "";

        /// <summary>Стороны обучаемой сети (X/O).</summary>
        public IReadOnlyList<string> LearnerSides { get; } = new[] { "X", "O" };

        /// <summary>За какую сторону играет обучаемая сеть (сохраняется в настройках).</summary>
        public string LearnerSide
        {
            get => _learnerSide;
            set
            {
                if (string.IsNullOrWhiteSpace(value) || _learnerSide == value) return;
                _learnerSide = value;
                _settings.TrainerLearnerSide = value;
                OnPropertyChanged();
                UpdatePreview();
                SettingsService.Save(_settings);
            }
        }
        private string _learnerSide = "X";

        /// <summary>Показывать ли панель настроек соперника (алгоритм opponent).</summary>
        public bool IsOpponentAlgorithm =>
            Algorithm.Equals("opponent", StringComparison.OrdinalIgnoreCase);

        // --- Игровые настройки плагина-соперника (например, вес обороны бота) ---

        /// <summary>
        /// Контрол игровых настроек выбранного плагина-соперника (новый экземпляр
        /// при каждой смене соперника). Настройки сохраняются в settings.json плагина,
        /// оттуда их читает CLI-тренер при создании соперника.
        /// </summary>
        public IPluginSettingsControl? OpponentGameSettingsControl
        {
            get => _opponentGameSettingsControl;
            private set => SetProperty(ref _opponentGameSettingsControl, value);
        }
        private IPluginSettingsControl? _opponentGameSettingsControl;

        /// <summary>Есть ли у соперника контрол игровых настроек.</summary>
        public bool HasOpponentGameSettingsControl => _opponentGameSettingsControl != null;

        // --- Плагин обучения и его контрол настроек ---

        /// <summary>Плагины, поддерживающие обучение (SupportsTraining = true).</summary>
        public IReadOnlyList<PluginChoiceItem> TrainingPlugins { get; }

        /// <summary>Выбранный плагин обучения; при смене — новый контрол настроек.</summary>
        public PluginChoiceItem? SelectedPlugin
        {
            get => _selectedPlugin;
            set
            {
                if (!SetProperty(ref _selectedPlugin, value)) return;

                _settings.TrainerPluginName = value?.Name ?? "";
                SettingsService.Save(_settings);

                TrainingSettingsControl = value?.Descriptor.CreateTrainingSettingsControl();
                _trainingSettingsControl?.ApplyAlgorithm(Algorithm);
                OnPropertyChanged(nameof(TrainingSettingsControl));
                OnPropertyChanged(nameof(TrainingSettingsPath));
                OnPropertyChanged(nameof(HasTrainingSettingsControl));
                UpdatePreview();
            }
        }
        private PluginChoiceItem? _selectedPlugin;

        /// <summary>Панель настроек обучения выбранного плагина (контрол из DLL).</summary>
        public IPluginSettingsControl? TrainingSettingsControl
        {
            get => _trainingSettingsControl;
            private set => SetProperty(ref _trainingSettingsControl, value);
        }
        private IPluginSettingsControl? _trainingSettingsControl;

        public bool HasTrainingSettingsControl => _trainingSettingsControl != null;

        /// <summary>JSON-файл настроек обучения плагина (его читает CLI-тренер).</summary>
        public string? TrainingSettingsPath => _selectedPlugin?.Descriptor.TrainingSettingsPath;

        // --- Дополнительно: лог консоли ---
        private string _consoleLogPath = "";
        public string ConsoleLogPath
        {
            get => _consoleLogPath;
            set { if (SetProperty(ref _consoleLogPath, value)) UpdatePreview(); }
        }

        // --- Превью команды и лог ---
        private string _commandPreview = "";
        public string CommandPreview { get => _commandPreview; private set => SetProperty(ref _commandPreview, value); }

        private readonly StringBuilder _logBuilder = new();
        private string _logText = "";
        public string LogText { get => _logText; private set => SetProperty(ref _logText, value); }

        private bool _isRunning;
        public bool IsRunning
        {
            get => _isRunning;
            private set
            {
                if (SetProperty(ref _isRunning, value))
                {
                    OnPropertyChanged(nameof(CanStart));
                    OnPropertyChanged(nameof(CanStop));
                }
            }
        }
        public bool CanStart => !IsRunning;
        public bool CanStop => IsRunning;

        public ICommand BrowseExeCommand { get; }
        public ICommand BrowseConsoleLogCommand { get; }
        public ICommand StartCommand { get; }
        public ICommand StopCommand { get; }
        public ICommand ClearLogCommand { get; }

        public TrainerViewModel(GameSettings settings)
            : this(settings, null)
        {
        }

        /// <summary>
        /// Конструктор с явным списком дескрипторов (для тестов); null —
        /// плагины из папки <c>Plugins</c> через <see cref="PluginLoader"/>.
        /// </summary>
        public TrainerViewModel(GameSettings settings,
            IReadOnlyList<IGamePluginDescriptor>? descriptors)
        {
            _settings = settings;

            // Только плагины, умеющие учиться (бот сюда не попадает).
            TrainingPlugins = (descriptors ?? PluginLoader.LoadPlugins())
                .Where(d => d.SupportsTraining)
                .Select(d => new PluginChoiceItem { Descriptor = d })
                .ToList();

            // Соперник — любой плагин: бот (без сетей) или сеть другого плагина.
            OpponentPlugins = (descriptors ?? PluginLoader.LoadPlugins())
                .Select(d => new PluginChoiceItem { Descriptor = d })
                .ToList();

            if (string.IsNullOrWhiteSpace(_settings.TrainerExePath))
                _settings.TrainerExePath = TryGuessTrainerPath();

            BrowseExeCommand = new RelayCommand(BrowseExe);
            BrowseConsoleLogCommand = new RelayCommand(BrowseConsoleLog);
            StartCommand = new RelayCommand(Start, () => CanStart);
            StopCommand = new RelayCommand(Stop, () => CanStop);
            ClearLogCommand = new RelayCommand(() => { _logBuilder.Clear(); LogText = ""; });

            _runner.OutputReceived += OnRunnerOutput;
            _runner.Exited += OnRunnerExited;
            _runner.ErrorOccurred += OnRunnerError;

            // Сохранённый выбор плагина, иначе первый обучаемый плагин.
            _selectedPlugin = TrainingPlugins.FirstOrDefault(
                p => string.Equals(p.Name, _settings.TrainerPluginName,
                    StringComparison.OrdinalIgnoreCase))
                ?? TrainingPlugins.FirstOrDefault();

            // Сохранённые настройки соперника (алгоритм opponent).
            _selectedOpponentPlugin = OpponentPlugins.FirstOrDefault(
                p => string.Equals(p.Name, _settings.TrainerOpponentPlugin,
                    StringComparison.OrdinalIgnoreCase))
                ?? OpponentPlugins.FirstOrDefault();
            _selectedOpponentNetwork = _settings.TrainerOpponentNetwork;
            _learnerSide = string.IsNullOrWhiteSpace(_settings.TrainerLearnerSide)
                ? "X"
                : _settings.TrainerLearnerSide;

            _trainingSettingsControl = _selectedPlugin?.Descriptor.CreateTrainingSettingsControl();
            _trainingSettingsControl?.ApplyAlgorithm(Algorithm);

            // Контрол игровых настроек соперника (если у плагина он есть).
            _opponentGameSettingsControl = _selectedOpponentPlugin?.Descriptor.CreateGameSettingsControl();

            UpdatePreview();
        }

        private void SaveCommandToSettings()
        {
            if (!string.IsNullOrWhiteSpace(CommandPreview))
            {
                _settings.TrainerCommand = CommandPreview;
                SettingsService.Save(_settings);
            }
        }

        private static string TryGuessTrainerPath()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string candidate = Path.Combine(baseDir, "GomokuGame.Trainer.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
            return "";
        }

        private void BrowseExe()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "GomokuGame.Trainer.exe|GomokuGame.Trainer.exe|Исполняемые файлы (*.exe)|*.exe|Все файлы|*.*",
                Title = "Выберите GomokuGame.Trainer.exe"
            };
            if (dlg.ShowDialog() == true)
            {
                TrainerExePath = dlg.FileName;
            }
        }

        private void BrowseConsoleLog()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Лог (*.txt)|*.txt|Все файлы|*.*",
                Title = "Файл для зеркалирования вывода консоли",
                FileName = string.IsNullOrWhiteSpace(ConsoleLogPath) ? "trainer_log.txt" : ConsoleLogPath,
                OverwritePrompt = false // consolelog перезаписывает файл при старте, спрашивать не нужно
            };
            if (dlg.ShowDialog() == true)
            {
                ConsoleLogPath = dlg.FileName;
            }
        }

        private List<string> BuildArgs()
        {
            var args = new List<string>
            {
                "train",
                $"width:{BoardWidth}",
                $"height:{BoardHeight}",
                $"win:{WinLength}",
                // Алгоритм и коррекция — настройки тренера (не плагина).
                $"algorithm:{Algorithm}",
                $"correction:{Correction}"
            };

            // Плагин обучения задаёт режим (цель обучения) и читает свой JSON.
            if (!string.IsNullOrWhiteSpace(SelectedPlugin?.Name))
                args.Add($"plugin:{SelectedPlugin!.Name}");

            // Соперник для алгоритма opponent: плагин (бот или сеть) + сторона.
            if (IsOpponentAlgorithm)
            {
                args.Add($"opponent:{SelectedOpponentPlugin?.Name ?? ""}");
                if (HasOpponentNetworks && !string.IsNullOrWhiteSpace(SelectedOpponentNetwork))
                    args.Add($"opponentnetwork:{SelectedOpponentNetwork}");
                args.Add($"side:{LearnerSide}");
            }

            // Настройки плагина обучения — JSON-файлом (его пишет контрол).
            if (!string.IsNullOrWhiteSpace(TrainingSettingsPath))
                args.Add($"settings:{TrainingSettingsPath}");

            if (!string.IsNullOrWhiteSpace(ConsoleLogPath))
                args.Add($"consolelog:{ConsoleLogPath}");

            return args;
        }

        private void UpdatePreview()
        {
            var args = BuildArgs();
            string exeName = string.IsNullOrWhiteSpace(TrainerExePath)
                ? "GomokuGame.Trainer.exe"
                : Path.GetFileName(TrainerExePath);
            var quoted = args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a);
            CommandPreview = exeName + " " + string.Join(" ", quoted);

            // Синхронизация с редактируемым полем и сохранение
            SaveCommandToSettings();
        }

        /// <summary>
        /// Валидация входных данных: общие параметры (поле, линия, пути) +
        /// проверка контрола настроек выбранного плагина. Возвращает список
        /// ошибок; пустой список — можно запускать.
        /// </summary>
        public IReadOnlyList<string> Validate()
        {
            var errors = new List<string>();

            // Поле — как в GameBoard: 5..30 по каждой оси, линия 3..min(ширина, высота).
            CheckRange(BoardWidth, 5, 30, "Ширина поля", errors);
            CheckRange(BoardHeight, 5, 30, "Высота поля", errors);
            CheckRange(WinLength, 3, Math.Min(BoardWidth, BoardHeight), "Длина линии", errors);

            // Лог консоли необязателен, но заданный путь должен разрешаться.
            CheckPath(ConsoleLogPath, "Лог консоли", errors);

            if (!Algorithms.Contains(Algorithm, StringComparer.OrdinalIgnoreCase))
                errors.Add($"Алгоритм: «{Algorithm}» — неизвестный (допустимо: {string.Join(", ", Algorithms)}).");
            if (!Corrections.Contains(Correction, StringComparer.OrdinalIgnoreCase))
                errors.Add($"Коррекция: «{Correction}» — неизвестная (допустимо: {string.Join(", ", Corrections)}).");

            if (SelectedPlugin == null)
            {
                errors.Add("Плагин обучения не выбран (нет плагинов, поддерживающих обучение).");
                return errors;
            }

            if (!SelectedPlugin.SupportsTraining)
                errors.Add($"Плагин «{SelectedPlugin.Name}» не поддерживает обучение.");

            if (string.IsNullOrWhiteSpace(TrainingSettingsPath))
                errors.Add($"Плагин «{SelectedPlugin.Name}» не указал файл настроек обучения.");
            else
                CheckPath(TrainingSettingsPath, "Файл настроек обучения", errors);

            // Соперник (алгоритм opponent): плагин, его сеть и сторона.
            if (IsOpponentAlgorithm)
            {
                if (SelectedOpponentPlugin == null)
                {
                    errors.Add("Соперник не выбран (алгоритм opponent требует плагин соперника).");
                }
                else if (HasOpponentNetworks)
                {
                    var networks = OpponentNetworks;
                    if (networks.Count == 0)
                    {
                        errors.Add($"У плагина «{SelectedOpponentPlugin.Name}» нет сетей — создайте сеть в настройках игры.");
                    }
                    else if (!string.IsNullOrWhiteSpace(SelectedOpponentNetwork)
                             && !networks.Contains(SelectedOpponentNetwork, StringComparer.OrdinalIgnoreCase))
                    {
                        errors.Add($"Сеть «{SelectedOpponentNetwork}» не найдена у плагина " +
                                   $"«{SelectedOpponentPlugin.Name}» (доступно: {string.Join(", ", networks)}).");
                    }
                }

                if (!LearnerSides.Contains(LearnerSide, StringComparer.OrdinalIgnoreCase))
                    errors.Add($"Сторона обучаемой сети: «{LearnerSide}» — допустимо X или O.");

                // Ошибки игровых настроек соперника (например, вес обороны бота).
                if (_opponentGameSettingsControl != null)
                    errors.AddRange(_opponentGameSettingsControl.Validate());
            }

            // Ошибки полей контрола настроек плагина.
            if (_trainingSettingsControl != null)
                errors.AddRange(_trainingSettingsControl.Validate());

            return errors;
        }

        private static void CheckRange(int value, int min, int max, string name, List<string> errors)
        {
            if (value < min || value > max)
                errors.Add($"{name}: {value} — допустимо от {min} до {max}.");
        }

        private static void CheckPath(string path, string name, List<string> errors)
        {
            // Путь необязателен; пустой — ключ просто не отправится.
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                Path.GetFullPath(path);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                errors.Add($"{name}: «{path}» — недопустимый путь.");
            }
        }

        private void Start()
        {
            UpdatePreview();
            if (string.IsNullOrWhiteSpace(TrainerExePath) || !File.Exists(TrainerExePath))
            {
                AppendLog("Не найден файл GomokuGame.Trainer.exe — укажи путь к нему через «Обзор».");
                return;
            }

            // Настройки плагина: сохраняем JSON перед запуском (страховка —
            // контрол пишет файл и сам, при каждом изменении поля).
            _trainingSettingsControl?.Save();
            // Игровые настройки соперника — тоже (тренер читает settings.json
            // плагина при создании соперника).
            OpponentGameSettingsControl?.Save();

            // Валидация параметров: при ошибках запуск не начинается.
            var errors = Validate();
            if (errors.Count > 0)
            {
                AppendLog("=== Запуск отменён: неверные параметры ===");
                foreach (string error in errors)
                    AppendLog(" - " + error);
                return;
            }

            AppendLog("=== Запуск: " + CommandPreview + " ===");
            IsRunning = true;
            _runner.Start(TrainerExePath, BuildArgs().ToArray());
        }

        private void Stop()
        {
            _runner.Stop();
            AppendLog("=== Остановлено пользователем ===");
            IsRunning = false;
        }

        private void OnRunnerOutput(string line)
        {
            Application.Current.Dispatcher.Invoke(() => AppendLog(line));
        }

        private void OnRunnerExited(int code)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                AppendLog($"=== Процесс завершён (код {code}) ===");
                IsRunning = false;
            });
        }

        private void OnRunnerError(string message)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                AppendLog("Ошибка запуска: " + message);
                IsRunning = false;
            });
        }

        private void AppendLog(string line)
        {
            _logBuilder.AppendLine(line);
            LogText = _logBuilder.ToString();
        }

        /// <summary>Вызывается из code-behind при закрытии окна.</summary>
        public void OnWindowClosing()
        {
            if (IsRunning)
                _runner.Stop();
        }
    }
}