using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using GomokuGame.Services;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;

namespace GomokuGame.ViewModels
{
    /// <summary>
    /// Главная VM игры. Компьютерная сторона (X или O) — это игровой плагин,
    /// выбранный в настройках: дескриптор из <see cref="PluginLoader"/>
    /// (папка Deploy\Plugins) + имя сети внутри плагина с сетями. За X и за O
    /// могут быть загружены два разных плагина одновременно.
    /// </summary>
    public class MainViewModel : ViewModelBase
    {
        // Плагины за стороны: плагин + дескриптор + имя сети (для сохранения).
        private IGamePlugin? _xPlugin;
        private IGamePluginDescriptor? _xDescriptor;
        private string? _xNetworkName;
        private string? _xPluginError;

        private IGamePlugin? _oPlugin;
        private IGamePluginDescriptor? _oDescriptor;
        private string? _oNetworkName;
        private string? _oPluginError;

        private GameBoard _board;
        private readonly GameSettings _settings;

        public GameSettings Settings => _settings;

        private GameLogger? _logger;

        // Нейтральная запись текущей партии: ход записывается ДО изменения
        // доски; после партии передаётся плагинам через LearnFromGame.
        private GameTranscript? _transcript;

        public ObservableCollection<CellViewModel> Cells { get; } = new();

        private CellState _currentPlayer = CellState.Own;
        public CellState CurrentPlayer
        {
            get => _currentPlayer;
            set
            {
                if (SetProperty(ref _currentPlayer, value))
                {
                    OnPropertyChanged(nameof(CurrentPlayerDisplay));
                    OnPropertyChanged(nameof(StatusText));
                }
            }
        }

        public string CurrentPlayerDisplay => CurrentPlayer == CellState.Own ? "X" : "O";

        private string _statusText = "Ход игрока X";
        public string StatusText
        {
            get => _statusText;
            set => SetProperty(ref _statusText, value);
        }

        private bool _isGameOver;
        public bool IsGameOver
        {
            get => _isGameOver;
            set => SetProperty(ref _isGameOver, value);
        }

        // Свойства для биндинга в XAML
        public int BoardWidth => _settings.BoardWidth;
        public int BoardHeight => _settings.BoardHeight;
        public string XColor => _settings.XColor;
        public string OColor => _settings.OColor;


        private bool IsCurrentPlayerComputer() =>
                        CurrentPlayer == CellState.Own ? _settings.XIsComputer : _settings.OIsComputer;

        /// <summary>Плагин текущей компьютерной стороны (null — не выбран).</summary>
        private IGamePlugin? CurrentPlugin() =>
            CurrentPlayer == CellState.Own ? _xPlugin : _oPlugin;

        private bool _isComputerThinking;
        public bool IsComputerThinking
        {
            get => _isComputerThinking;
            set => SetProperty(ref _isComputerThinking, value);
        }


        public ICommand CellClickCommand { get; }
        public ICommand NewGameCommand { get; }
        public ICommand OpenSettingsCommand { get; }
        public ICommand OpenTrainerCommand { get; }

        public MainViewModel()
        {
            _settings = SettingsService.Load();
            _settings.PropertyChanged += OnSettingsChanged;

            RebuildPlugins();   // ← плагины за стороны из настроек

            _board = new GameBoard(_settings.BoardWidth, _settings.BoardHeight, _settings.WinLength);

            // Первая партия после запуска тоже должна иметь запись
            // (NewGame в конструкторе не вызывается).
            _transcript = new GameTranscript(
                _settings.BoardWidth, _settings.BoardHeight, _settings.WinLength);

            CellClickCommand = new RelayCommand<CellViewModel>(
                OnCellClick, c => c != null && c.IsEmpty && !IsGameOver);
            NewGameCommand = new RelayCommand(NewGame);
            OpenSettingsCommand = new RelayCommand(OpenSettings);
            OpenTrainerCommand = new RelayCommand(OpenTrainer);

            InitializeBoard();
        }

        /// <summary>
        /// Пересоздать плагины за стороны по настройкам. Компьютерная сторона
        /// без выбранного плагина остаётся без плагина — ход она делать не
        /// будет, диагностика уходит в статус.
        /// </summary>
        private void RebuildPlugins()
        {
            _xPlugin = null;
            _oPlugin = null;
            _xDescriptor = null;
            _oDescriptor = null;
            _xNetworkName = null;
            _oNetworkName = null;
            _xPluginError = null;
            _oPluginError = null;

            if (_settings.XIsComputer)
                BuildSidePlugin(_settings.XBot, side: "X",
                    out _xPlugin, out _xDescriptor, out _xNetworkName, out _xPluginError);

            if (_settings.OIsComputer)
                BuildSidePlugin(_settings.OBot, side: "O",
                    out _oPlugin, out _oDescriptor, out _oNetworkName, out _oPluginError);
        }

        private static void BuildSidePlugin(
            SideBotSettings bot,
            string side,
            out IGamePlugin? plugin,
            out IGamePluginDescriptor? descriptor,
            out string? networkName,
            out string? error)
        {
            plugin = null;
            descriptor = null;
            networkName = null;
            error = null;

            if (string.IsNullOrWhiteSpace(bot.PluginName))
            {
                error = $"Плагин {side} не выбран — настройте соперника в настройках игры";
                return;
            }

            var d = PluginLoader.FindPlugin(bot.PluginName);
            if (d == null)
            {
                // Плагин не найден: показываем, что загрузилось и почему.
                var loaded = string.Join(", ", PluginLoader.LoadPlugins().Select(p => p.Name));
                var errs = PluginLoader.LastErrors.Count > 0
                    ? " Ошибки: " + string.Join(" | ", PluginLoader.LastErrors)
                    : "";
                error = $"Плагин {side} '{bot.PluginName}' не найден. Загружено: [{loaded}].{errs}";
                return;
            }

            try
            {
                plugin = d.CreatePlugin(bot.NetworkName);
                descriptor = d;
                networkName = bot.NetworkName;
            }
            catch (Exception ex)
            {
                // Сетевой плагин не создался (битый файл сети и т.п.) —
                // сторона остаётся без плагина; диагностика — в статусе.
                error = $"Ошибка плагина {side} '{bot.PluginName}': {ex.GetType().Name}: {ex.Message}";
            }
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(GameSettings.BoardWidth)
                || e.PropertyName == nameof(GameSettings.BoardHeight)
                || e.PropertyName == nameof(GameSettings.WinLength)
                || e.PropertyName == nameof(GameSettings.SelectedNetwork)
                || e.PropertyName == nameof(GameSettings.XIsComputer)
                || e.PropertyName == nameof(GameSettings.OIsComputer)
                || e.PropertyName == nameof(GameSettings.XBot)
                || e.PropertyName == nameof(GameSettings.OBot))
            {
                RebuildPlugins();
                NewGame();
            }
            else if (e.PropertyName == nameof(GameSettings.XColor)
                  || e.PropertyName == nameof(GameSettings.OColor))
            {
                OnPropertyChanged(nameof(XColor));
                OnPropertyChanged(nameof(OColor));
            }
        }

        private void InitializeBoard()
        {
            Cells.Clear();
            for (int r = 0; r < _settings.BoardHeight; r++)
                for (int c = 0; c < _settings.BoardWidth; c++)
                    Cells.Add(new CellViewModel(r, c));

            OnPropertyChanged(nameof(BoardWidth));
            OnPropertyChanged(nameof(BoardHeight));
        }

        private void OnCellClick(CellViewModel? cell)
        {
            if (cell == null || IsGameOver) return;
            if (IsComputerThinking) return;
            if (IsCurrentPlayerComputer()) return;   // ← если текущий — компьютер, игнор
            if (!cell.IsEmpty) return;

            MakeMove(cell);
        }

        public void SaveCurrentLog()
        {
            _logger?.Save();
        }

        /// <summary>
        /// Сохранить состояние плагинов за стороны (обученные сети — в папки
        /// плагинов). Вызывается при закрытии окна.
        /// </summary>
        public void SavePlugins()
        {
            SaveSidePlugin(_xPlugin, _xDescriptor, _xNetworkName);
            SaveSidePlugin(_oPlugin, _oDescriptor, _oNetworkName);
        }

        private static void SaveSidePlugin(
            IGamePlugin? plugin,
            IGamePluginDescriptor? descriptor,
            string? networkName)
        {
            if (plugin == null || descriptor == null) return;

            try
            {
                descriptor.SavePlugin(plugin, networkName);
            }
            catch
            {
                // Сохранение не должно ронять закрытие окна.
            }
        }

        private void MakeMove(CellViewModel cell)
        {
            // Запись партии: ход ДО изменения доски. Ход человека и ход
            // компьютера записываются одинаково — обучающая обвязка
            // (критичность, семплы) остаётся внутри плагина.
            if (_transcript != null)
            {
                _transcript.AddMove(new TranscriptMove
                {
                    Field = Playfield.From(_board, CurrentPlayer),
                    Player = CurrentPlayer,
                    X = cell.Col,
                    Y = cell.Row
                });
            }

            cell.State = CurrentPlayer;
            _board[cell.Row, cell.Col] = CurrentPlayer;

            // Лог
            _logger?.LogMove(_board, CurrentPlayer, cell.Row, cell.Col);

            var winLine = _board.GetWinningLine(cell.Row, cell.Col, CurrentPlayer);
            if (winLine != null)
            {
                HighlightWinningLine(winLine);
                StatusText = StatusStrings.Win(CurrentPlayer);
                IsGameOver = true;

                _logger?.LogResult(CurrentPlayer, _board.GetMoveCount());   // ← нужен счётчик ходов
                _logger?.Save();

                FinishGame(CurrentPlayer);
                return;
            }

            if (_board.IsFull())
            {
                StatusText = StatusStrings.Draw;
                IsGameOver = true;

                _logger?.LogResult(CellState.Empty, _board.GetMoveCount());
                _logger?.Save();

                FinishGame(CellState.Empty);
                return;
            }

            CurrentPlayer = CurrentPlayer == CellState.Own ? CellState.Enemy : CellState.Own;
            StatusText = StatusStrings.Turn(CurrentPlayer);
            ScheduleComputerMoveIfNeeded();
        }

        private void FinishGame(CellState winner)
        {
            if (_transcript == null) return;

            _transcript.Complete(winner);

            // Обучение идёт по нейтральной записи партии через плагин:
            // плагин сам решает, ЧЕМУ и КАК учиться. Оба плагина учатся
            // на общей партии (как и в self-play движка).
            foreach (var (plugin, descriptor, network) in new[]
            {
                (_xPlugin, _xDescriptor, _xNetworkName),
                (_oPlugin, _oDescriptor, _oNetworkName)
            })
            {
                if (plugin == null || descriptor == null) continue;

                try
                {
                    if (plugin is ITrainingPlugin trainingPlugin)
                        trainingPlugin.LearnFromGame(_transcript);
                    descriptor.SavePlugin(plugin, network);
                }
                catch
                {
                    // Сбой обучения/сохранения одного плагина не должен
                    // мешать остальным.
                }
            }
        }

        private void ScheduleComputerMoveIfNeeded()
        {
            if (IsGameOver) return;
            if (!IsCurrentPlayerComputer()) return;   // ← если человек — выходим

            IsComputerThinking = true;

            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                IsComputerThinking = false;
                MakeComputerMove();
            };
            timer.Start();
        }

        private void MakeComputerMove()
        {
            if (IsGameOver) return;
            if (!IsCurrentPlayerComputer()) return;

            var plugin = CurrentPlugin();
            if (plugin == null)
            {
                // Компьютерная сторона без плагина: не играем, диагностируем.
                StatusText = (CurrentPlayer == CellState.Own ? _xPluginError : _oPluginError)
                    ?? "Плагин не выбран — настройте соперника в настройках игры";
                IsGameOver = true;
                return;
            }

            // Позиция ДО хода — снимок чистого поля для записи партии.
            var fieldBefore = Playfield.From(_board, CurrentPlayer);

            // Ход выбирает плагин (контракт IMovePlugin): вход — поле только
            // для чтения, выход — координаты. ε-greedy/обвязка — внутри плагина.
            PluginMove? move;
            try
            {
                move = plugin.ChooseMove(fieldBefore);
            }
            catch (Exception ex)
            {
                // Исключение плагина не должно ронять UI: партию останавливаем,
                // диагностику показываем в статусе.
                IsGameOver = true;
                StatusText = $"Ошибка плагина: {ex.Message}";
                return;
            }

            if (move == null) return;

            var (row, col) = (move.Value.Y, move.Value.X);
            var player = CurrentPlayer;

            // Движок проверяет ход участника сам: ответ плагина —
            // недоверенные данные. Нелегальный ход — баг плагина, а не
            // состояние доски: перезаписывать фишку или индексировать
            // массив за границами нельзя.
            try
            {
                GameSession.EnsureLegalMove(_board, player, row, col);
            }
            catch (InvalidOperationException ex)
            {
                // Чужой код не должен ронять UI: партию не продолжаем,
                // диагностику показываем в статусе.
                IsGameOver = true;
                StatusText = $"Ошибка плагина: {ex.Message}";
                return;
            }

            var cell = Cells.First(c => c.Row == row && c.Col == col);
            MakeMove(cell);
        }



        private void HighlightWinningLine(List<(int Row, int Col)> line)
        {
            foreach (var (r, c) in line)
            {
                var cellVm = Cells.FirstOrDefault(x => x.Row == r && x.Col == c);
                if (cellVm != null) cellVm.IsWinning = true;
            }
        }

        private void NewGame()
        {
            _board = new GameBoard(_settings.BoardWidth, _settings.BoardHeight, _settings.WinLength);
            InitializeBoard();

            // Новая партия — новая нейтральная запись (для обучения плагина).
            _transcript = new GameTranscript(
                _settings.BoardWidth, _settings.BoardHeight, _settings.WinLength);

            IsGameOver = false;
            CurrentPlayer = CellState.Own;
            StatusText = StatusStrings.Turn(CellState.Own);

            // Логгер
            string logDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "My Games", "GomokuGame", "logs");
            Directory.CreateDirectory(logDir);
            string logPath = Path.Combine(logDir, $"game_{DateTime.Now:yyyyMMdd_HHmmss}.txt");

            _logger?.Save();   // сохранить предыдущий лог, если был
            _logger = null;

            if (_settings.EnableGameLog)
            {
                logDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "My Games", "GomokuGame", "logs");
                Directory.CreateDirectory(logDir);
                logPath = Path.Combine(logDir, $"game_{DateTime.Now:yyyyMMdd_HHmmss}.txt");

                _logger = new GameLogger(logPath);
                _logger.LogHeader(
                    _settings.BoardWidth, _settings.BoardHeight, _settings.WinLength,
                    _settings.XIsComputer ? BotDisplayName(_settings.XBot) : "Human",
                    _settings.OIsComputer ? BotDisplayName(_settings.OBot) : "Human");
            }

            ScheduleComputerMoveIfNeeded();
        }

        /// <summary>Отображаемое имя бота стороны: «Плагин (сеть)».</summary>
        private static string BotDisplayName(SideBotSettings bot)
        {
            if (string.IsNullOrWhiteSpace(bot.PluginName))
                return "Плагин не выбран";

            return string.IsNullOrEmpty(bot.NetworkName)
                ? bot.PluginName
                : $"{bot.PluginName} ({bot.NetworkName})";
        }


        private void OpenSettings()
        {
            var vm = new SettingsViewModel(_settings);

            var window = new SettingsWindow
            {
                DataContext = vm,
                Owner = System.Windows.Application.Current.MainWindow
            };

            vm.RequestClose += result =>
            {
                if (result == true)
                {
                    vm.ApplyTo(_settings);
                    SettingsService.Save(_settings);   // ← сохраняем на диск
                }
                window.Close();
            };

            window.ShowDialog();
        }

        private void OpenTrainer()
        {
            var vm = new TrainerViewModel(_settings);
            var window = new TrainerWindow
            {
                DataContext = vm,
                Owner = System.Windows.Application.Current.MainWindow
            };
            // Немодальное окно: можно свернуть и продолжить играть, пока трейнер работает
            window.Show();
        }
    }
}