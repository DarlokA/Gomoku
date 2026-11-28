using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using GomokuGame.ViewModels;

namespace GomokuGame
{
    public partial class TrainerWindow : Window
    {
        private TrainerViewModel? _vm;

        public TrainerWindow()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Closing += OnClosingWindow;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _vm = DataContext as TrainerViewModel;
            if (_vm != null)
                _vm.PropertyChanged += OnVmPropertyChanged;
        }

        private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TrainerViewModel.LogText))
            {
                LogScroll.ScrollToEnd();
            }
        }

        private void OnClosingWindow(object? sender, CancelEventArgs e)
        {
            _vm?.OnWindowClosing();
        }

        /// <summary>Обработка Enter в поле командной строки — эквивалентна кнопке «Применить».</summary>
        private void CommandLineTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && _vm?.ApplyCommandLineCommand.CanExecute(null) == true)
            {
                _vm.ApplyCommandLineCommand.Execute(null);
                e.Handled = true;
            }
        }
    }
}