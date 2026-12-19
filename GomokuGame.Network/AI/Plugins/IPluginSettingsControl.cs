using System.Collections.Generic;

namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Контрол настроек плагина, который возвращает
    /// <see cref="IGamePluginDescriptor.CreateGameSettingsControl"/> или
    /// <see cref="IGamePluginDescriptor.CreateTrainingSettingsControl"/>.
    ///
    /// Контрол — это WPF-элемент (<c>System.Windows.FrameworkElement</c>,
    /// обычно UserControl) внутри DLL плагина: движок не знает, какие
    /// поля там есть, и просто показывает его в окне настроек.
    ///
    /// Настройки контрол хранит сам в JSON-файле плагина
    /// (<see cref="SettingsPath"/>): сохранение — при изменении полей и
    /// по <see cref="Save"/> (вызывается окном перед запуском/сохранением).
    /// </summary>
    public interface IPluginSettingsControl
    {
        /// <summary>Путь к JSON-файлу, в котором контрол хранит свои настройки.</summary>
        string SettingsPath { get; }

        /// <summary>Сохранить текущие значения контрола в <see cref="SettingsPath"/>.</summary>
        void Save();

        /// <summary>
        /// Проверить настройки перед запуском (например, обучения).
        /// Пустой список — ошибок нет. Текст ошибки показывается оператору.
        /// </summary>
        IReadOnlyList<string> Validate() => System.Array.Empty<string>();

        /// <summary>
        /// Сообщить контролу выбранный в тренере алгоритм обучения
        /// (standard / bot / league / genetic). Контрол может показывать и
        /// проверять только настройки этого алгоритма; по умолчанию — не
        /// реагирует.
        /// </summary>
        void ApplyAlgorithm(string algorithm) { }
    }
}