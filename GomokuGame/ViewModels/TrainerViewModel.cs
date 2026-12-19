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
            new[] { "standard", "bot", "league", "genetic" };

        /// <summary>Доступные режимы коррекции весов.</summary>
        public IReadOnlyList<string> Corrections { get; } =
            new[] { "FULL", "ONCE", "OFF", "ALL" };

        /// <summary>Выбранный алгоритм обучения (сохраняется в настройках).</summary>
        public string Algorithm
        {
            get => _settings.TrainerAlgorithm;
            set
            {
                if (string.IsNullOrWhiteSpace(value) || _settings.TrainerAlgorithm == value) return;
                _settings.TrainerAlgorithm = value;
                OnPropertyChanged();
                // Контрол плагина показывает/проверяет настройки выбранного алгоритма.
                _trainingSettingsControl?.ApplyAlgorithm(value);
                UpdatePreview();
                SettingsService.Save(_settings);
            }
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

            _trainingSettingsControl = _selectedPlugin?.Descriptor.CreateTrainingSettingsControl();
            _trainingSettingsControl?.ApplyAlgorithm(Algorithm);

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