using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace GomokuGame.Models
{
    public class GameSettings : INotifyPropertyChanged
    {
        private int _boardWidth = 15;
        private int _boardHeight = 15;
        private int _winLength = 5;
        private string _xColor = "#1976D2";
        private string _oColor = "#D32F2F";
        
        private bool _enableGameLog = false;

        /// <summary>
        /// Вести лог партий в текстовый файл.
        /// </summary>
        public bool EnableGameLog
        {
            get => _enableGameLog;
            set
            {
                if (_enableGameLog == value) return;
                _enableGameLog = value;
                OnPropertyChanged();
            }
        }

        private string _trainerExePath = "";
        /// <summary>
        /// Путь к GomokuGame.Trainer.exe — запоминается между запусками игры.
        /// </summary>
        public string TrainerExePath
        {
            get => _trainerExePath;
            set
            {
                if (_trainerExePath == value) return;
                _trainerExePath = value;
                OnPropertyChanged();
            }
        }

        public int BoardWidth
        {
            get => _boardWidth;
            set
            {
                if (_boardWidth == value) return;
                _boardWidth = value;
                OnPropertyChanged();
            }
        }

        public int BoardHeight
        {
            get => _boardHeight;
            set
            {
                if (_boardHeight == value) return;
                _boardHeight = value;
                OnPropertyChanged();
            }
        }

        public int WinLength
        {
            get => _winLength;
            set
            {
                if (_winLength == value) return;
                _winLength = value;
                OnPropertyChanged();
            }
        }

        public string XColor
        {
            get => _xColor;
            set { if (_xColor == value) return; _xColor = value; OnPropertyChanged(); }
        }

        public string OColor
        {
            get => _oColor;
            set { if (_oColor == value) return; _oColor = value; OnPropertyChanged(); }
        }

        private bool _xIsComputer;
        private bool _oIsComputer;
        private string _selectedNetwork = "network_a_15_big";

        private SideBotSettings _xBot = new();
        private SideBotSettings _oBot = new();

        /// <summary>
        /// Бот за X: плагин (из Deploy\Plugins) + сеть внутри плагина.
        /// Заполняется из настроек UI; при старте партии MainViewModel
        /// создаёт плагин через дескриптор из PluginLoader.
        ///
        /// Сеттер нужен System.Text.Json: get-only свойства объектов
        /// десериализатор пропускает (настройки ботов терялись при загрузке).
        /// </summary>
        public SideBotSettings XBot
        {
            get => _xBot;
            set
            {
                var next = value ?? new SideBotSettings();
                if (ReferenceEquals(_xBot, next)) return;

                _xBot.Changed -= OnSideBotChanged;
                _xBot = next;
                _xBot.Changed += OnSideBotChanged;
                OnPropertyChanged();
            }
        }

        /// <summary>Бот за O: плагин + сеть внутри плагина.</summary>
        public SideBotSettings OBot
        {
            get => _oBot;
            set
            {
                var next = value ?? new SideBotSettings();
                if (ReferenceEquals(_oBot, next)) return;

                _oBot.Changed -= OnSideBotChanged;
                _oBot = next;
                _oBot.Changed += OnSideBotChanged;
                OnPropertyChanged();
            }
        }

        public GameSettings()
        {
            _xBot.Changed += OnSideBotChanged;
            _oBot.Changed += OnSideBotChanged;
        }

        private void OnSideBotChanged(object? sender, EventArgs e)
        {
            OnPropertyChanged(ReferenceEquals(sender, _xBot)
                ? nameof(XBot)
                : nameof(OBot));
        }

        /// <summary>
        /// Крестики играет компьютер.
        /// </summary>
        public bool XIsComputer
        {
            get => _xIsComputer;
            set
            {
                if (_xIsComputer == value) return;
                _xIsComputer = value;
                OnPropertyChanged();
            }
        }

        /// <summary>
        /// Нолики играет компьютер.
        /// </summary>
        public bool OIsComputer
        {
            get => _oIsComputer;
            set
            {
                if (_oIsComputer == value) return;
                _oIsComputer = value;
                OnPropertyChanged();
            }
        }

        /// <summary>
        /// Имя выбранной сети (без .json). Файл: Documents\My Games\GomokuGame\{name}.json
        /// </summary>
        public string SelectedNetwork
        {
            get => _selectedNetwork;
            set
            {
                if (_selectedNetwork == value) return;
                _selectedNetwork = value;
                OnPropertyChanged();
            }
        }

        private string _trainerCommand = "";
        /// <summary>
        /// Сохранённая командная строка тренера (BuildArgs) для восстановления
        /// параметров UI при следующем открытии окна.
        /// </summary>
        public string TrainerCommand
        {
            get => _trainerCommand;
            set
            {
                if (_trainerCommand == value) return;
                _trainerCommand = value;
                OnPropertyChanged();
            }
        }

        private string _trainerPluginName = "";
        /// <summary>
        /// Имя плагина обучения, выбранного в окне тренера. Настройки самого
        /// плагина хранятся в его JSON-файле, здесь — только выбор плагина.
        /// </summary>
        public string TrainerPluginName
        {
            get => _trainerPluginName;
            set
            {
                if (_trainerPluginName == value) return;
                _trainerPluginName = value;
                OnPropertyChanged();
            }
        }

        private string _trainerAlgorithm = "standard";
        /// <summary>
        /// Алгоритм обучения, выбранный в окне тренера (standard / bot /
        /// league / genetic). Настройка тренера (движка), а не плагина.
        /// </summary>
        public string TrainerAlgorithm
        {
            get => _trainerAlgorithm;
            set
            {
                if (_trainerAlgorithm == value) return;
                _trainerAlgorithm = value;
                OnPropertyChanged();
            }
        }

        private string _trainerCorrection = "FULL";
        /// <summary>
        /// Режим коррекции весов, выбранный в окне тренера
        /// (FULL / ONCE / OFF / ALL). Настройка тренера (движка), а не плагина.
        /// </summary>
        public string TrainerCorrection
        {
            get => _trainerCorrection;
            set
            {
                if (_trainerCorrection == value) return;
                _trainerCorrection = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}