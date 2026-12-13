using GomokuGame.AI.Configuration;
using GomokuGame.Models;
using GomokuGame.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Input;

namespace GomokuGame.ViewModels
{
    public class TrainerViewModel : ViewModelBase
    {
        private readonly GameSettings _settings;
        private readonly TrainerRunner _runner = new();

        public List<string> Modes { get; } = new() { "A", "B", "C", "D", "E" };
        public List<string> Algorithms { get; } = new() { "standard", "bot", "league", "genetic" };
        public List<string> CorrectionModes { get; } = new() { "FULL", "ONCE", "OFF", "ALL" };
        public List<string> AvailableNetworks { get; }

        // --- Train / Match / MatchLog ---
        private bool _isTrainMode = true;
        public bool IsTrainMode
        {
            get => _isTrainMode;
            set
            {
                if (SetProperty(ref _isTrainMode, value))
                {
                    // В train-режиме matchlog недоступен.
                    if (value) IsMatchLogMode = false;

                    OnPropertyChanged(nameof(IsMatchMode));
                    // Поле «Партий» разблокируется в match: там games обязателен.
                    OnPropertyChanged(nameof(IsGamesEditable));
                    UpdatePreview();
                }
            }
        }
        public bool IsMatchMode
        {
            get => !_isTrainMode;
            set => IsTrainMode = !value;
        }

        /// <summary>
        /// true — матч-режим запускает команду matchlog (одна партия с
        /// записью ходов в log-файл) вместо match. Включается чекбоксом UI
        /// или разбором команды matchlog из редактируемой строки.
        /// </summary>
        private bool _isMatchLogMode;
        public bool IsMatchLogMode
        {
            get => _isMatchLogMode;
            set
            {
                if (SetProperty(ref _isMatchLogMode, value))
                {
                    // Включённый matchlog автоматически выводит из train-режима.
                    if (value) IsTrainMode = false;
                    UpdatePreview();
                }
            }
        }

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

        // --- Общие параметры поля ---
        private int _boardWidth = 9;
        public int BoardWidth { get => _boardWidth; set { if (SetProperty(ref _boardWidth, value)) UpdatePreview(); } }

        private int _boardHeight = 9;
        public int BoardHeight { get => _boardHeight; set { if (SetProperty(ref _boardHeight, value)) UpdatePreview(); } }

        private int _winLength = 5;
        public int WinLength { get => _winLength; set { if (SetProperty(ref _winLength, value)) UpdatePreview(); } }

        private int _games = 10000;
        public int Games { get => _games; set { if (SetProperty(ref _games, value)) UpdatePreview(); } }

        private bool _isInfinite;
        public bool IsInfinite
        {
            get => _isInfinite;
            set
            {
                if (SetProperty(ref _isInfinite, value))
                {
                    OnPropertyChanged(nameof(IsGamesEditable));
                    UpdatePreview();
                }
            }
        }

        // В match бесконечного режима нет (games обязателен > 0),
        // поэтому поле партий доступно всегда, кроме train+∞.
        public bool IsGamesEditable => !IsInfinite || IsMatchMode;

        // --- Train-параметры ---
        private double _learningRate = 0.001;
        public double LearningRate { get => _learningRate; set { if (SetProperty(ref _learningRate, value)) UpdatePreview(); } }

        private double _epsilon = 0.3;
        public double Epsilon { get => _epsilon; set { if (SetProperty(ref _epsilon, value)) UpdatePreview(); } }

        private double _decay = 0.9995;
        public double Decay { get => _decay; set { if (SetProperty(ref _decay, value)) UpdatePreview(); } }

        /// <summary>
        /// false — явно отправлять decay: (прежнее поведение UI);
        /// true — decay: не отправляется, тренер считает затухание сам
        /// так, чтобы epsilon дошёл до 0.1 за долю партий DecayTarget.
        /// </summary>
        private bool _useAutoDecay;
        public bool UseAutoDecay { get => _useAutoDecay; set { if (SetProperty(ref _useAutoDecay, value)) UpdatePreview(); } }

        private double _decayTarget = 0.85;
        public double DecayTarget { get => _decayTarget; set { if (SetProperty(ref _decayTarget, value)) UpdatePreview(); } }

        private int _seed = 42;
        public int Seed { get => _seed; set { if (SetProperty(ref _seed, value)) UpdatePreview(); } }

        private string _mode = "D";
        public string Mode { get => _mode; set { if (SetProperty(ref _mode, value)) UpdatePreview(); } }

        private string _saveName = "network";
        public string SaveName { get => _saveName; set { if (SetProperty(ref _saveName, value)) UpdatePreview(); } }

        private bool _showDemo = true;
        public bool ShowDemo { get => _showDemo; set { if (SetProperty(ref _showDemo, value)) UpdatePreview(); } }

        // --- Genetic-параметры ---
        private int _population = 8;
        public int Population { get => _population; set { if (SetProperty(ref _population, value)) UpdatePreview(); } }

        private int _eliteCount = 4;
        public int EliteCount { get => _eliteCount; set { if (SetProperty(ref _eliteCount, value)) UpdatePreview(); } }

        private double _mutationSigma = 0.05;
        public double MutationSigma { get => _mutationSigma; set { if (SetProperty(ref _mutationSigma, value)) UpdatePreview(); } }

        private int _gamesPerPair = 100;
        public int GamesPerPair { get => _gamesPerPair; set { if (SetProperty(ref _gamesPerPair, value)) UpdatePreview(); } }

        private int _cycles = 3;
        public int Cycles { get => _cycles; set { if (SetProperty(ref _cycles, value)) UpdatePreview(); } }


        private int _chunk = 500;
        public int Chunk { get => _chunk; set { if (SetProperty(ref _chunk, value)) UpdatePreview(); } }

        private int _warmupGames = 500;
        public int WarmupGames { get => _warmupGames; set { if (SetProperty(ref _warmupGames, value)) UpdatePreview(); } }

        private int _snapshotEvery = 100;
        public int SnapshotEvery { get => _snapshotEvery; set { if (SetProperty(ref _snapshotEvery, value)) UpdatePreview(); } }

        private string _algorithm = "standard";
        public string Algorithm
        {
            get => _algorithm;
            set
            {
                if (SetProperty(ref _algorithm, value))
                {
                    OnPropertyChanged(nameof(IsLeagueMode));
                    OnPropertyChanged(nameof(IsGeneticMode));
                    UpdatePreview();
                }
            }
        }

        public bool IsGeneticMode => Algorithm == "genetic";
        public bool IsLeagueMode => Algorithm == "league";

        private string _correctionMode = "FULL";
        public string CorrectionMode
        {
            get => _correctionMode;
            set
            {
                if (SetProperty(ref _correctionMode, value))
                    UpdatePreview();
            }
        }

        // --- Match-параметры ---
        private string _fileA = "network";
        public string FileA { get => _fileA; set { if (SetProperty(ref _fileA, value)) UpdatePreview(); } }

        private string _fileB = "network";
        public string FileB { get => _fileB; set { if (SetProperty(ref _fileB, value)) UpdatePreview(); } }

        // --- MatchLog-параметры (команда matchlog: epsilon: и log:) ---
        private double _matchEpsilon = 0.0;
        public double MatchEpsilon { get => _matchEpsilon; set { if (SetProperty(ref _matchEpsilon, value)) UpdatePreview(); } }

        private string _gameLogPath = "";
        public string GameLogPath { get => _gameLogPath; set { if (SetProperty(ref _gameLogPath, value)) UpdatePreview(); } }

        // --- Дополнительные параметры ---
        // Пустая топология = тренер использует свой default (TopologyParser.DefaultValue).
        private string _topology = "";
        public string Topology
        {
            get => _topology;
            set
            {
                if (SetProperty(ref _topology, value))
                {
                    OnPropertyChanged(nameof(IsTopologyDefault));
                    UpdatePreview();
                }
            }
        }

        /// <summary>Топология не задана — будет использовано значение по умолчанию тренера.</summary>
        public bool IsTopologyDefault => string.IsNullOrWhiteSpace(_topology);

        // Путь к зеркалу вывода консоли (consolelog:) — работает со всеми командами.
        private string _consoleLogPath = "";
        public string ConsoleLogPath
        {
            get => _consoleLogPath;
            set { if (SetProperty(ref _consoleLogPath, value)) UpdatePreview(); }
        }

        // --- Превью команды и лог ---
        private string _commandPreview = "";
        public string CommandPreview { get => _commandPreview; private set => SetProperty(ref _commandPreview, value); }

        /// <summary>
        /// Редактируемая командная строка. Биндится с LostFocus (коммит).
        /// При изменении полей UI (через UpdatePreview) также обновляется программно —
        /// парсинг при этом блокируется флагом _isApplyingParsedCommand.
        /// </summary>
        private string _commandLineText = "";
        public string CommandLineText
        {
            get => _commandLineText;
            set
            {
                if (SetProperty(ref _commandLineText, value))
                {
                    // Рекурсия запрещена: ParseCommandLine → сеттеры → UpdatePreview →
                    // программное write в это же свойство.
                    if (!_isApplyingParsedCommand)
                        ParseCommandLine(value);

                    SaveCommandToSettings();
                }
            }
        }

        /// <summary>Применить командную строку из текстового поля (коммит по кнопке или Enter).</summary>
        public ICommand ApplyCommandLineCommand { get; }

        // Флаг для защиты от рекурсии парсинга
        private bool _isApplyingParsedCommand = false;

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
        public ICommand BrowseGameLogCommand { get; }
        public ICommand ResetTopologyCommand { get; }
        public ICommand StartCommand { get; }
        public ICommand StopCommand { get; }
        public ICommand ClearLogCommand { get; }

        public TrainerViewModel(GameSettings settings)
        {
            _settings = settings;

            AvailableNetworks = AiService.GetAvailableNetworks();
            if (!AvailableNetworks.Contains("random"))
                AvailableNetworks.Insert(0, "random");

            if (string.IsNullOrWhiteSpace(_settings.TrainerExePath))
                _settings.TrainerExePath = TryGuessTrainerPath();

            BrowseExeCommand = new RelayCommand(BrowseExe);
            BrowseConsoleLogCommand = new RelayCommand(BrowseConsoleLog);
            BrowseGameLogCommand = new RelayCommand(BrowseGameLog);
            ResetTopologyCommand = new RelayCommand(() => Topology = "");
            ApplyCommandLineCommand = new RelayCommand(ApplyCommandLine);
            StartCommand = new RelayCommand(Start, () => CanStart);
            StopCommand = new RelayCommand(Stop, () => CanStop);
            ClearLogCommand = new RelayCommand(() => { _logBuilder.Clear(); LogText = ""; });

            _runner.OutputReceived += OnRunnerOutput;
            _runner.Exited += OnRunnerExited;
            _runner.ErrorOccurred += OnRunnerError;

            // Загрузка сохранённой командной строки (если есть)
            if (!string.IsNullOrWhiteSpace(_settings.TrainerCommand))
            {
                CommandLineText = _settings.TrainerCommand;
            }
            else
            {
                UpdatePreview();
            }
        }

        private void SaveCommandToSettings()
        {
            if (!string.IsNullOrWhiteSpace(CommandPreview))
            {
                _settings.TrainerCommand = CommandPreview;
                SettingsService.Save(_settings);
            }
        }

        /// <summary>
        /// Коммит редактируемой командной строки: парсит поле и заполняет UI.
        /// Вызывается по кнопке «Применить» или Enter в TextBox (бэворк — UpdateSourceTrigger=LostFocus).
        /// </summary>
        private void ApplyCommandLine()
        {
            ParseCommandLine(CommandLineText);
        }

        /// <summary>
        /// Парсит командную строку из текстового поля и заполняет свойства UI.
        /// Обрабатывает токен "train"/"match"/"matchlog", а также ключи в формате key:value
        /// с поддержкой кавычек для значений, содержащих пробелы.
        /// </summary>
        private void ParseCommandLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            // Разбиваем на токены, учитывая кавычки
            var tokens = new List<string>();
            var current = new StringBuilder();
            bool inQuotes = false;
            foreach (char c in text)
            {
                if (c == '"')
                {
                    inQuotes = !inQuotes;
                }
                else if (c == ' ' && !inQuotes)
                {
                    if (current.Length > 0)
                    {
                        tokens.Add(current.ToString());
                        current.Clear();
                    }
                }
                else
                {
                    current.Append(c);
                }
            }
            if (current.Length > 0)
                tokens.Add(current.ToString());

            if (tokens.Count == 0) return;

            // Флаг: сеттеры полей вызывают UpdatePreview, тот не должен перепарсить строку
            _isApplyingParsedCommand = true;
            try
            {
                // Строка может начинаться и с команды ("train ..."), и с пути
                // к exe ("GomokuGame.Trainer.exe train ...") — путь игнорируется,
                // exe берётся из поля TrainerExePath.
                int tokenIdx = 0;
                if (tokenIdx < tokens.Count && !IsCommandToken(tokens[tokenIdx]))
                    tokenIdx++; // путь к exe

                string command = "";
                if (tokenIdx < tokens.Count)
                {
                    command = tokens[tokenIdx].ToLowerInvariant();
                    switch (command)
                    {
                        case "train":
                            IsTrainMode = true;
                            break;
                        case "match":
                            IsTrainMode = false;
                            IsMatchLogMode = false;
                            break;
                        case "matchlog":
                            IsTrainMode = false;
                            IsMatchLogMode = true;
                            break;
                    }
                    tokenIdx++;
                }

                // В train без явного decay: тренер считает затухание сам —
                // считаем строку авто-режимом; SetArg("decay") переключит на ручной.
                if (command == "train")
                    UseAutoDecay = true;

                // Остальные токены — key:value
                for (int i = tokenIdx; i < tokens.Count; i++)
                {
                    string token = tokens[i];
                    int sep = token.IndexOf(':');
                    if (sep <= 0) continue;

                    string key = token.Substring(0, sep).ToLowerInvariant();
                    string value = token.Substring(sep + 1);

                    SetArg(key, value, command);
                }
            }
            finally
            {
                _isApplyingParsedCommand = false;
            }
        }

        /// <summary>
        /// Токен — имя команды тренера (train/match/matchlog), регистр не важен.
        /// Используется разбором строки, чтобы отличить команду от пути к exe.
        /// </summary>
        private static bool IsCommandToken(string token)
            => token.Equals("train", StringComparison.OrdinalIgnoreCase)
            || token.Equals("match", StringComparison.OrdinalIgnoreCase)
            || token.Equals("matchlog", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Применяет один ключ key:value к полям UI.
        /// command — команда из разбираемой строки (train/match/matchlog):
        /// часть ключей зависит от команды (epsilon у train — стартовый epsilon
        /// обучения, у matchlog — epsilon партий матча; log — только matchlog).
        /// </summary>
        private void SetArg(string key, string value, string command = "")
        {
            switch (key)
            {
                case "board":
                    // Старый ключ board:N — квадратное поле N×N (алиас).
                    if (int.TryParse(value, out int b)) { BoardWidth = b; BoardHeight = b; }
                    break;
                case "width":
                    if (int.TryParse(value, out int bw)) BoardWidth = bw;
                    break;
                case "height":
                    if (int.TryParse(value, out int bh)) BoardHeight = bh;
                    break;
                case "win":
                    if (int.TryParse(value, out int w)) WinLength = w;
                    break;
                case "games":
                    if (int.TryParse(value, out int g))
                    {
                        Games = g;
                        IsInfinite = g <= 0;
                    }
                    break;
                case "lr":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double lr)) LearningRate = lr;
                    break;
                case "epsilon":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double ep))
                    {
                        // epsilon у matchlog — epsilon играющих сетей в матче,
                        // у остальных команд — стартовый epsilon обучения.
                        if (command == "matchlog") MatchEpsilon = ep;
                        else Epsilon = ep;
                    }
                    break;
                case "log":
                    // Лог ходов партии (только matchlog).
                    GameLogPath = value;
                    break;
                case "decay":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double dc))
                    {
                        // Явный decay: в строке — значит ручной режим затухания.
                        Decay = dc;
                        UseAutoDecay = false;
                    }
                    break;
                case "decaytarget":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double dt))
                    {
                        // decayTarget: имеет смысл только без явного decay: — авто-режим.
                        DecayTarget = dt;
                        UseAutoDecay = true;
                    }
                    break;
                case "seed":
                    if (int.TryParse(value, out int sd)) Seed = sd;
                    break;
                case "mode":
                    if (MatchesOption(Modes, value, out string? m)) Mode = m!;
                    break;
                case "save":
                    SaveName = value;
                    break;
                case "demo":
                    ShowDemo = value == "1";
                    break;
                case "chunk":
                    if (int.TryParse(value, out int ch)) Chunk = ch;
                    break;
                case "algorithm":
                    if (MatchesOption(Algorithms, value, out string? alg)) Algorithm = alg!;
                    break;
                case "correction":
                    if (MatchesOption(CorrectionModes, value, out string? corr)) CorrectionMode = corr!;
                    break;
                case "warmup":
                    if (int.TryParse(value, out int wu)) WarmupGames = wu;
                    break;
                case "snapshotevery":
                    if (int.TryParse(value, out int se)) SnapshotEvery = se;
                    break;
                case "population":
                    if (int.TryParse(value, out int p)) Population = p;
                    break;
                case "elitecount":
                    if (int.TryParse(value, out int ec)) EliteCount = ec;
                    break;
                case "mutationsigma":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms)) MutationSigma = ms;
                    break;
                case "gamesperpair":
                    if (int.TryParse(value, out int gp)) GamesPerPair = gp;
                    break;
                case "cycles":
                    if (int.TryParse(value, out int cy)) Cycles = cy;
                    break;
                case "x":
                    FileA = value;
                    break;
                case "o":
                    FileB = value;
                    break;
                case "topology":
                    Topology = value;
                    break;
                case "consolelog":
                    ConsoleLogPath = value;
                    break;
            }
        }

        /// <summary>
        /// Проверяет, содержит ли список значение (case-insensitive).
        /// Возвращает найденный вариант (оригинальный регистр из списка) или null.
        /// </summary>
        private static bool MatchesOption(IList<string> list, string value, [NotNullWhen(true)] out string? matched)
        {
            matched = list.FirstOrDefault(o => string.Equals(o, value, StringComparison.OrdinalIgnoreCase));
            return matched != null;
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

        private void BrowseGameLog()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Лог партии (*.txt)|*.txt|Все файлы|*.*",
                Title = "Файл лога ходов партии (log:)",
                FileName = string.IsNullOrWhiteSpace(GameLogPath) ? "match_log.txt" : GameLogPath,
                OverwritePrompt = false // matchlog перезаписывает файл, спрашивать не нужно
            };
            if (dlg.ShowDialog() == true)
            {
                GameLogPath = dlg.FileName;
            }
        }

        private List<string> BuildArgs()
        {
            var ci = CultureInfo.InvariantCulture;
            var args = new List<string>();

            if (IsMatchMode)
            {
                if (IsMatchLogMode)
                {
                    // matchlog board:9 win:5 x:network o:network epsilon:0 [log:match.txt] [consolelog:...]
                    // Одна партия с записью каждого хода; лимита партий у matchlog нет.
                    args.Add("matchlog");
                    args.Add($"width:{BoardWidth}");
                    args.Add($"height:{BoardHeight}");
                    args.Add($"win:{WinLength}");
                    args.Add($"x:{FileA}");
                    args.Add($"o:{FileB}");
                    args.Add($"epsilon:{MatchEpsilon.ToString(ci)}");

                    if (!string.IsNullOrWhiteSpace(GameLogPath))
                        args.Add($"log:{GameLogPath}");
                }
                else
                {
                    // match board:9 win:5 games:1000 x:network o:network [consolelog:...]
                    // Бесконечного режима у match нет: games отправляется всегда
                    // (games:0 дал бы пустой матч и деление на games в отчёте).
                    args.Add("match");
                    args.Add($"width:{BoardWidth}");
                    args.Add($"height:{BoardHeight}");
                    args.Add($"win:{WinLength}");
                    args.Add($"games:{Games}");
                    args.Add($"x:{FileA}");
                    args.Add($"o:{FileB}");
                }

                if (!string.IsNullOrWhiteSpace(ConsoleLogPath))
                    args.Add($"consolelog:{ConsoleLogPath}");
            }
            else
            {
                // train algorithm:standard board:9 win:5 games:10000 lr:0.001 ...
                // genetic использует только board/win/mode/chunk/save/seed/topology
                // + свои ключи; games/lr/epsilon/decay/correction/demo им
                // игнорируются и в строку не добавляются (без шума).
                bool geneticMode = Algorithm == "genetic";

                args.Add("train");
                args.Add($"algorithm:{Algorithm}");
                args.Add($"width:{BoardWidth}");
                args.Add($"height:{BoardHeight}");
                args.Add($"win:{WinLength}");

                if (!geneticMode)
                {
                    args.Add($"games:{(IsInfinite ? 0 : Games)}");
                    args.Add($"lr:{LearningRate.ToString(ci)}");
                    args.Add($"epsilon:{Epsilon.ToString(ci)}");
                    // Явный decay: либо авто-режим тренера (decay: не отправляется,
                    // затухание считается по decayTarget:).
                    if (UseAutoDecay)
                        args.Add($"decayTarget:{DecayTarget.ToString(ci)}");
                    else
                        args.Add($"decay:{Decay.ToString(ci)}");
                }

                args.Add($"seed:{Seed}");
                args.Add($"mode:{Mode}");
                args.Add($"save:{(string.IsNullOrWhiteSpace(SaveName) ? "network" : SaveName)}");

                if (!geneticMode)
                {
                    args.Add($"demo:{(ShowDemo ? 1 : 0)}");
                    args.Add($"correction:{CorrectionMode}");
                }

                args.Add($"chunk:{Chunk}");

                // topology: шлём только если пользователь её задал —
                // иначе тренер применит своё значение по умолчанию.
                if (!string.IsNullOrWhiteSpace(Topology))
                    args.Add($"topology:{Topology.Trim()}");

                if (!string.IsNullOrWhiteSpace(ConsoleLogPath))
                    args.Add($"consolelog:{ConsoleLogPath}");

                // league-специфичные
                if (Algorithm == "league")
                {
                    args.Add($"warmup:{WarmupGames}");
                    args.Add($"snapshotEvery:{SnapshotEvery}");
                }

                // genetic-специфичные
                if (Algorithm == "genetic")
                {
                    args.Add($"population:{Population}");
                    args.Add($"eliteCount:{EliteCount}");
                    args.Add($"mutationSigma:{MutationSigma.ToString(ci)}");
                    args.Add($"gamesPerPair:{GamesPerPair}");
                    args.Add($"cycles:{Cycles}");
                }
            }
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
            _isApplyingParsedCommand = true;
            try
            {
                CommandLineText = CommandPreview;
            }
            finally
            {
                _isApplyingParsedCommand = false;
            }
        }

        /// <summary>
        /// Валидация входных данных: проверяет параметры, которые уйдут в командную
        /// строку текущего режима (train/match/matchlog, алгоритм). Возвращает список
        /// ошибок; пустой список — данные пригодны к запуску. Рамки зеркалят движок
        /// (GameBoard: поле 5..30, длина линии 3..min) и парсеры CLI тренера.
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

            if (IsMatchMode)
            {
                if (IsMatchLogMode)
                {
                    // matchlog: epsilon играющих сетей и путь лога ходов.
                    CheckUnit(MatchEpsilon, "Epsilon матча", errors);
                    CheckPath(GameLogPath, "Лог партии", errors);
                }
                else
                {
                    // match: games <= 0 тренер отклоняет сам (exit 1) — ловим здесь.
                    if (Games <= 0)
                        errors.Add($"Партий: {Games} — для матча нужно больше 0.");
                }
                return errors;
            }

            // --- train ---
            // Пустое имя сети заменяется тренером на "network"; иначе — без
            // символов, запрещённых в именах файлов (иначе упадёт часами позже,
            // при сохранении результата).
            if (!string.IsNullOrWhiteSpace(SaveName)
                && SaveName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                errors.Add($"Имя сети: «{SaveName}» содержит символы, недопустимые в имени файла.");

            // Пустая топология = дефолт тренера; заданную проверяем сразу,
            // чтобы FormatException не прервал обучение уже на старте.
            if (!string.IsNullOrWhiteSpace(Topology))
            {
                try
                {
                    TopologyParser.Parse(Topology);
                }
                catch (FormatException ex)
                {
                    errors.Add("Топология: " + ex.Message);
                }
            }

            CheckAtLeast(Chunk, 1, "Chunk", errors);

            if (IsGeneticMode)
            {
                // genetic игнорирует games/lr/epsilon/decay и прочие градиентные
                // ключи — валидируем только то, что реально уйдёт в команду.
                CheckAtLeast(Population, 2, "Популяция", errors);
                CheckRange(EliteCount, 1, Population, "Элита", errors);
                if (!double.IsFinite(MutationSigma) || MutationSigma < 0)
                    errors.Add($"Мутация σ: {Format(MutationSigma)} — нужно не меньше 0.");
                CheckAtLeast(GamesPerPair, 1, "Пар на пару", errors);
                CheckAtLeast(Cycles, 0, "Циклов", errors);
                return errors;
            }

            // standard/bot/league: в «бесконечном» режиме games:0 шлётся намеренно.
            if (!IsInfinite && Games <= 0)
                errors.Add($"Партий: {Games} — укажите больше 0 или включите «Бесконечное».");
            if (!double.IsFinite(LearningRate) || LearningRate <= 0)
                errors.Add($"LR: {Format(LearningRate)} — нужно больше 0.");
            CheckUnit(Epsilon, "Epsilon", errors);

            if (UseAutoDecay)
            {
                // Доля партий: от (0, 1] — при 0 тренер делит на ноль в авто-decay.
                if (!double.IsFinite(DecayTarget) || DecayTarget <= 0 || DecayTarget > 1)
                    errors.Add($"Доля партий (decayTarget): {Format(DecayTarget)} — допустимо больше 0 и не больше 1.");
            }
            else if (!double.IsFinite(Decay) || Decay <= 0 || Decay > 1)
            {
                errors.Add($"Decay: {Format(Decay)} — допустимо больше 0 и не больше 1.");
            }

            if (IsLeagueMode)
            {
                CheckAtLeast(WarmupGames, 0, "WarmUp", errors);
                CheckAtLeast(SnapshotEvery, 1, "Snapshot", errors);
            }

            return errors;
        }

        /// <summary>Дробное значение для сообщения об ошибке (точка, как в CLI).</summary>
        private static string Format(double value)
            => value.ToString(CultureInfo.InvariantCulture);

        private static void CheckRange(int value, int min, int max, string name, List<string> errors)
        {
            if (value < min || value > max)
                errors.Add($"{name}: {value} — допустимо от {min} до {max}.");
        }

        private static void CheckAtLeast(int value, int min, string name, List<string> errors)
        {
            if (value < min)
                errors.Add($"{name}: {value} — минимальное значение {min}.");
        }

        private static void CheckUnit(double value, string name, List<string> errors)
        {
            if (!double.IsFinite(value) || value < 0 || value > 1)
                errors.Add($"{name}: {Format(value)} — допустимо от 0 до 1.");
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