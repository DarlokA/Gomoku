using System.Windows;
using GomokuGame.Utils;

namespace GomokuGame
{
    public partial class SettingsWindow : Window
    {
        public SettingsWindow()
        {
            InitializeComponent();
            WindowIconTheme.Apply(this);
        }
    }
}