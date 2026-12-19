namespace GomokuGame.Plugins.ThreatBlockBot
{
    /// <summary>
    /// Игровые настройки бота ThreatBlockBot (файл
    /// <c>Документы\My Games\GomokuGame\ThreatBlockBot\settings.json</c>).
    /// Редактируются контролом <c>BotGameSettingsControl</c>.
    /// </summary>
    public sealed class BotGameSettings
    {
        /// <summary>
        /// Вес обороны (блокировки угроз противника) относительно атаки.
        /// 1.0 — атака и оборона равнозначны; меньше 1 — бот атакует
        /// активнее и прощает часть угроз.
        /// </summary>
        public double DefenseWeight { get; set; } = 1.0;
    }
}