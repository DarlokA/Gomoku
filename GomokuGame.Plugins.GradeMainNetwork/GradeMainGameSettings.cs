namespace GomokuGame.Plugins.GradeMainNetwork
{
    /// <summary>
    /// Игровые настройки сетевого плагина GradeMain (файл
    /// <c>Документы\My Games\GomokuGame\GradeMainNetwork\settings.json</c>).
    /// Редактируются контролом <c>GradeMainGameSettingsControl</c>.
    /// </summary>
    public sealed class GradeMainGameSettings
    {
        /// <summary>
        /// Ротация оценки (TTA): усреднение выхода сети по 4 ориентациям поля.
        /// В обычной игре выключено (быстрее), включается для точной оценки.
        /// </summary>
        public bool UseRotatingEvaluation { get; set; }
    }
}