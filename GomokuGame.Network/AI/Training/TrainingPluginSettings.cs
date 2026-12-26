namespace GomokuGame.AI.Training
{
    /// <summary>
    /// JSON-настройки ОБУЧЕНИЯ плагина (файл <c>training.json</c> в папке
    /// плагина). Их редактирует контрол настроек обучения плагина, а
    /// CLI-тренер читает по ключу <c>settings:&lt;путь&gt;</c>.
    ///
    /// Настройки разделены на секции:
    /// <list type="bullet">
    /// <item><see cref="Common"/> — общие для всех алгоритмов обучения;</item>
    /// <item><see cref="Gradient"/> — только градиентные алгоритмы
    /// (standard, bot, league);</item>
    /// <item><see cref="League"/> — только алгоритм league;</item>
    /// <item><see cref="Genetic"/> — только генетический алгоритм (genetic).</item>
    /// </list>
    /// Выбор алгоритма обучения и режима коррекции — НЕ здесь: они являются
    /// настройками тренера (движка), а не плагина, и передаются ключами
    /// командной строки <c>algorithm:</c> и <c>correction:</c>.
    ///
    /// Режим обучения задаётся выбранным ПЛАГИНОМ (ключ CLI <c>plugin:</c>),
    /// а не полем JSON: у каждого плагина-режима своя цель обучения.
    /// </summary>
    public sealed class TrainingPluginSettings
    {
        /// <summary>Общие настройки — применяются любым алгоритмом обучения.</summary>
        public TrainingCommonSettings Common { get; set; } = new();

        /// <summary>Настройки градиентных алгоритмов (standard, bot, league).</summary>
        public TrainingGradientSettings Gradient { get; set; } = new();

        /// <summary>Настройки алгоритма league (в дополнение к Gradient).</summary>
        public TrainingLeagueSettings League { get; set; } = new();

        /// <summary>Настройки генетического алгоритма (genetic).</summary>
        public TrainingGeneticSettings Genetic { get; set; } = new();
    }

    /// <summary>
    /// Общие настройки обучения (секция <see cref="TrainingPluginSettings.Common"/>):
    /// имеют смысл для любого алгоритма.
    /// </summary>
    public sealed class TrainingCommonSettings
    {
        /// <summary>Сид случайной инициализации (0 — случайный).</summary>
        public int Seed { get; set; } = 42;

        /// <summary>Размер чанка обучения (для генетики — партий обучения на цикл).</summary>
        public int Chunk { get; set; } = 500;

        /// <summary>Топология сети; пустая строка — значение по умолчанию тренера.</summary>
        public string Topology { get; set; } = "";

        /// <summary>Имя сохраняемой сети (без .json).</summary>
        public string SaveName { get; set; } = "network";
    }

    /// <summary>
    /// Настройки градиентных алгоритмов обучения (standard, bot, league).
    /// Генетический алгоритм их не использует.
    /// </summary>
    public sealed class TrainingGradientSettings
    {
        /// <summary>Количество партий обучения (0 — бесконечно, до Ctrl+C).</summary>
        public int Games { get; set; } = 10000;

        /// <summary>Скорость обучения (lr).</summary>
        public double LearningRate { get; set; } = 0.001;

        /// <summary>Дисконт будущей награды (цели режимов B–D).</summary>
        public double Discount { get; set; } = 0.9;

        /// <summary>Вес атаки (α) в режиме AttackDefenseShaping.</summary>
        public double AttackWeight { get; set; } = 0.4;

        /// <summary>Вес защиты (β) в режиме AttackDefenseShaping.</summary>
        public double DefenseWeight { get; set; } = 0.6;

        /// <summary>
        /// Цель обучения на ходе победителя (плагин H): последний ход победителя
        /// получает эту оценку (по умолчанию 1.0), первый — 0.5 (NeutralValue).
        /// </summary>
        public double WinnerMoveValue { get; set; } = 1.0;

        /// <summary>Стартовый epsilon исследования.</summary>
        public double Epsilon { get; set; } = 0.3;

        /// <summary>true — decay задан явно (Decay); false — авто-затухание по DecayTargetFraction.</summary>
        public bool DecayExplicit { get; set; } = true;

        /// <summary>Явный коэффициент затухания epsilon (если DecayExplicit).</summary>
        public double Decay { get; set; } = 0.9995;

        /// <summary>Доля партий, за которую epsilon доходит до 0.1 (авто-затухание).</summary>
        public double DecayTargetFraction { get; set; } = 0.85;

        /// <summary>Показывать демо-партию после каждого чанка.</summary>
        public bool ShowDemo { get; set; } = true;
    }

    /// <summary>
    /// Настройки алгоритма league (секция <see cref="TrainingPluginSettings.League"/>).
    /// </summary>
    public sealed class TrainingLeagueSettings
    {
        /// <summary>Партий warmup в лиге.</summary>
        public int Warmup { get; set; } = 500;

        /// <summary>Сохранять снимок лиги каждые N партий.</summary>
        public int SnapshotEvery { get; set; } = 100;
    }

    /// <summary>
    /// Настройки генетического алгоритма обучения (секция
    /// <see cref="TrainingPluginSettings.Genetic"/>).
    /// </summary>
    public sealed class TrainingGeneticSettings
    {
        /// <summary>Размер популяции генетики.</summary>
        public int Population { get; set; } = 8;

        /// <summary>Число элитных особей генетики.</summary>
        public int EliteCount { get; set; } = 4;

        /// <summary>Сигма мутации генетики.</summary>
        public double MutationSigma { get; set; } = 0.05;

        /// <summary>Партий на пару особей генетики.</summary>
        public int GamesPerPair { get; set; } = 100;

        /// <summary>Максимальное число циклов генетики (0 — бесконечно).</summary>
        public int Cycles { get; set; } = 3;
    }
}
