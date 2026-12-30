using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace GomokuGame.Utils
{
    /// <summary>
    /// Иконка заголовка окна, зависящая от темы Windows:
    /// светлая тема → window-icon-light.png (контрастная),
    /// тёмная тема → window-icon-dark.png.
    /// Тема читается из реестра при создании окна (HKCU\...\Themes\Personalize\AppsUseLightTheme).
    /// </summary>
    public static class WindowIconTheme
    {
        private static readonly ImageSource LightIcon = LoadIcon("window-icon-light.png");
        private static readonly ImageSource DarkIcon = LoadIcon("window-icon-dark.png");

        /// <summary>
        /// Загружает иконку из ресурсов приложения (pack URI из кода
        /// BitmapImage не разрешается — используется GetResourceStream).
        /// </summary>
        private static ImageSource LoadIcon(string fileName)
        {
            var uri = new Uri($"pack://application:,,,/Assets/{fileName}", UriKind.Absolute);
            var stream = Application.GetResourceStream(uri).Stream;
            using (stream)
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
        }

        /// <summary>
        /// Возвращает иконку заголовка для текущей темы Windows.
        /// </summary>
        public static ImageSource GetIcon()
        {
            return IsLightTheme() ? LightIcon : DarkIcon;
        }

        /// <summary>
        /// Применяет иконку заголовка окну по текущей теме Windows.
        /// </summary>
        public static void Apply(Window window)
        {
            if (window == null) throw new ArgumentNullException(nameof(window));
            window.Icon = GetIcon();
        }

        /// <summary>
        /// appsUseLightTheme == 1 → светлая тема. Ошибка чтения реестра → тёмная.
        /// </summary>
        private static bool IsLightTheme()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                var value = key?.GetValue("AppsUseLightTheme");
                return value is int i && i == 1;
            }
            catch
            {
                return false;
            }
        }
    }
}