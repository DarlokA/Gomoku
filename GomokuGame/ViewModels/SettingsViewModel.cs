using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using GomokuGame.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace GomokuGame.ViewModels
{
    public class SettingsViewModel : ViewModelBase
    {
        private static int maxWinLength(int minDimension) => System.Math.Min(7, minDimension);

        public bool EnableGameLog
        {
            get => _enableGameLog;
            set => SetProperty(ref _enableGameLog, value);
        }
        private bool _enableGameLog;

        public int BoardWidth
        {
            get => _boardWidth;
            set
            {
                if (SetProperty(ref _boardWidth, value))
                    OnBoardDimensionChanged();
            }
        }
        private int _boardWidth;

        public int BoardHeight
        {
            get => _boardHeight;
            set
            {
                if (SetProperty(ref _boardHeight, value))
                    OnBoardDimensionChanged();
            }
        }
        private int _boardHeight;

        private void OnBoardDimensionChanged()
        {
            int limit = maxWinLength(System.Math.Min(BoardWidth, BoardHeight));
            if (WinLength > limit)
                WinLength = limit;
            OnPropertyChanged(nameof(MaxWinLength));
            OnPropertyChanged(nameof(CanSave));
        }

        public int WinLength
        {
            get => _winLength;
            set
            {
                int clamped = System.Math.Clamp(
                    value, 3, maxWinLength(System.Math.Min(BoardWidth, BoardHeight)));
                if (SetProperty(ref _winLength, clamped))
                    OnPropertyChanged(nameof(CanSave));
            }
        }
        private int _winLength;

        public IReadOnlyList<ColorItem> Palette => ColorPalette.Standard;

        public ColorItem XColor
        {
            get => _xColor;
            set => SetProperty(ref _xColor, value);
        }
        private ColorItem _xColor;

        public ColorItem OColor
        {
            get => _oColor;
            set => SetProperty(ref _oColor, value);
        }
        private ColorItem _oColor;

        public int MaxWinLength =>
            maxWinLength(System.Math.Min(BoardWidth, BoardHeight));

        public bool CanSave =>
            BoardWidth >= 5 && BoardWidth <= 30
            && BoardHeight >= 5 && BoardHeight <= 30
            && WinLength >= 3 && WinLength <= MaxWinLength;

        public ICommand SaveCommand { get; }
        public ICommand CancelCommand { get; }

        public event System.Action<bool?>? RequestClose;


        public bool IsXHuman
        {
            get => !XIsComputer;
            set { if (value) XIsComputer = false; }
        }

        public bool IsXComputer
        {
            get => XIsComputer;
            set { if (value) XIsComputer = true; }
        }

        private bool XIsComputer
        {
            get => _xIsComputer;
            set
            {
                if (SetProperty(ref _xIsComputer, value))
                {
                    OnPropertyChanged(nameof(IsXHuman));
                    OnPropertyChanged(nameof(IsXComputer));
                    OnPropertyChanged(nameof(AnyComputer));
                }
            }
        }
        private bool _xIsComputer;

        public bool IsOHuman
        {
            get => !OIsComputer;
            set { if (value) OIsComputer = false; }
        }

        public bool IsOComputer
        {
            get => OIsComputer;
            set { if (value) OIsComputer = true; }
        }

        private bool OIsComputer
        {
            get => _oIsComputer;
            set
            {
                if (SetProperty(ref _oIsComputer, value))
                {
                    OnPropertyChanged(nameof(IsOHuman));
                    OnPropertyChanged(nameof(IsOComputer));
                    OnPropertyChanged(nameof(AnyComputer));
                }
            }
        }
        private bool _oIsComputer;

        public bool AnyComputer => XIsComputer || OIsComputer;

        // --- Выбор плагинов соперников (по одному на сторону) ---

        /// <summary>Все загруженные плагины (Deploy\Plugins).</summary>
        public IReadOnlyList<PluginChoiceItem> XPluginOptions { get; }
        public IReadOnlyList<PluginChoiceItem> OPluginOptions { get; }

        /// <summary>Контрол игровых настроек плагина X (панель настроек).</summary>
        public IPluginSettingsControl? XSettingsControl
        {
            get => _xSettingsControl;
            private set => SetProperty(ref _xSettingsControl, value);
        }
        private IPluginSettingsControl? _xSettingsControl;

        /// <summary>Контрол игровых настроек плагина O (панель настроек).</summary>
        public IPluginSettingsControl? OSettingsControl
        {
            get => _oSettingsControl;
            private set => SetProperty(ref _oSettingsControl, value);
        }
        private IPluginSettingsControl? _oSettingsControl;

        /// <summary>Плагин за X; при смене — пересчёт списка его сетей и панели настроек.</summary>
        public PluginChoiceItem? XPlugin
        {
            get => _xPlugin;
            set
            {
                if (!SetProperty(ref _xPlugin, value)) return;
                RefreshXNetworks();
                OnPropertyChanged(nameof(XHasNetworks));
                OnPropertyChanged(nameof(XNetworkOptions));
                XSettingsControl = _xPlugin?.Descriptor.CreateGameSettingsControl();
            }
        }
        private PluginChoiceItem? _xPlugin;

        /// <summary>Плагин за O; при смене — пересчёт списка его сетей и панели настроек.</summary>
        public PluginChoiceItem? OPlugin
        {
            get => _oPlugin;
            set
            {
                if (!SetProperty(ref _oPlugin, value)) return;
                RefreshONetworks();
                OnPropertyChanged(nameof(OHasNetworks));
                OnPropertyChanged(nameof(ONetworkOptions));
                OSettingsControl = _oPlugin?.Descriptor.CreateGameSettingsControl();
            }
        }
        private PluginChoiceItem? _oPlugin;

        /// <summary>Сеть внутри плагина X (для плагинов с сетями).</summary>
        public string? XNetwork
        {
            get => _xNetwork;
            set => SetProperty(ref _xNetwork, value);
        }
        private string? _xNetwork;

        /// <summary>Сеть внутри плагина O (для плагинов с сетями).</summary>
        public string? ONetwork
        {
            get => _oNetwork;
            set => SetProperty(ref _oNetwork, value);
        }
        private string? _oNetwork;

        public bool XHasNetworks => _xPlugin?.HasNetworks == true;
        public bool OHasNetworks => _oPlugin?.HasNetworks == true;

        public IReadOnlyList<string> XNetworkOptions =>
            _xPlugin?.HasNetworks == true ? _xPlugin.Descriptor.GetAvailableNetworks()
                                          : Array.Empty<string>();

        public IReadOnlyList<string> ONetworkOptions =>
            _oPlugin?.HasNetworks == true ? _oPlugin.Descriptor.GetAvailableNetworks()
                                          : Array.Empty<string>();

        private void RefreshXNetworks()
        {
            var options = XNetworkOptions;
            if (options.Count == 0) { _xNetwork = null; return; }
            if (_xNetwork == null || !options.Contains(_xNetwork))
                _xNetwork = options[0];
        }

        private void RefreshONetworks()
        {
            var options = ONetworkOptions;
            if (options.Count == 0) { _oNetwork = null; return; }
            if (_oNetwork == null || !options.Contains(_oNetwork))
                _oNetwork = options[0];
        }

        // --- Конструктор ---

        public SettingsViewModel(GameSettings source)
        {
            _enableGameLog = source.EnableGameLog;
            _boardWidth = source.BoardWidth;
            _boardHeight = source.BoardHeight;
            _winLength = System.Math.Clamp(source.WinLength, 3, 9);
            _xColor = ColorPalette.FindByHex(source.XColor);
            _oColor = ColorPalette.FindByHex(source.OColor);

            _xIsComputer = source.XIsComputer;
            _oIsComputer = source.OIsComputer;

            // Плагины из Deploy\Plugins; сохранённые имена ищем в списке.
            var descriptors = PluginLoader.LoadPlugins();
            XPluginOptions = descriptors
                .Select(d => new PluginChoiceItem { Descriptor = d }).ToList();
            OPluginOptions = XPluginOptions;   // один и тот же список на обе стороны

            _xPlugin = XPluginOptions.FirstOrDefault(
                p => string.Equals(p.Name, source.XBot.PluginName,
                    System.StringComparison.OrdinalIgnoreCase));
            _oPlugin = OPluginOptions.FirstOrDefault(
                p => string.Equals(p.Name, source.OBot.PluginName,
                    System.StringComparison.OrdinalIgnoreCase));

            // Сохранённая сеть, либо первая из доступных у плагина.
            RefreshXNetworks();
            if (!string.IsNullOrEmpty(source.XBot.NetworkName))
                _xNetwork = source.XBot.NetworkName;
            RefreshONetworks();
            if (!string.IsNullOrEmpty(source.OBot.NetworkName))
                _oNetwork = source.OBot.NetworkName;

            // Панели настроек выбранных плагинов (контролы из DLL плагинов).
            XSettingsControl = _xPlugin?.Descriptor.CreateGameSettingsControl();
            OSettingsControl = _oPlugin?.Descriptor.CreateGameSettingsControl();

            SaveCommand = new RelayCommand(() => RequestClose?.Invoke(true), () => CanSave);
            CancelCommand = new RelayCommand(() => RequestClose?.Invoke(false));
        }

        // --- ApplyTo ---

        public void ApplyTo(GameSettings target)
        {
            // Настройки плагинов сохраняем в их JSON-файлы (контролы сами
            // пишут файлы при изменении, Save — страховка перед закрытием).
            XSettingsControl?.Save();
            OSettingsControl?.Save();

            target.EnableGameLog = EnableGameLog;
            target.BoardWidth = BoardWidth;
            target.BoardHeight = BoardHeight;
            target.WinLength = WinLength;
            target.XColor = XColor.Hex;
            target.OColor = OColor.Hex;
            target.XIsComputer = XIsComputer;
            target.OIsComputer = OIsComputer;

            // Выбор плагинов за стороны (имена — для serialизации в settings.json).
            target.XBot.PluginName = XPlugin?.Name ?? "";
            target.XBot.NetworkName = XHasNetworks ? XNetwork ?? "" : "";
            target.OBot.PluginName = OPlugin?.Name ?? "";
            target.OBot.NetworkName = OHasNetworks ? ONetwork ?? "" : "";
        }
    }
}