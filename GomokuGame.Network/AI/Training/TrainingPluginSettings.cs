namespace GomokuGame.AI.Training
{
    /// <summary>
    /// JSON-настройки ОБУЧЕНИЯ плагина (файл <c>training.json</c> в папке
    /// плагина). Их редактирует контрол настроек обучения плагина, а
    /// CLI-тренер читает по ключу <c>settings:&lt;путь&gt;</c>.
    ///
    /// Это формат GradeMain-плагина (сетевой плагин обучения): режим целей,
    /// гиперпараметры, параметры запуска обучения, лиги и генетики.
    /// Общие для всех плагинов параметры (размер поля, длина линии), а также
    /// выбор алгоритма обучения и режима коррекции — НЕ здесь: они являются
    /// настройками тренера (движка), а не плагина, и передаются ключами
    /// командной строки <c>algorithm:</c> и <c>correction:</c>.
    ///
    /// Строковое поле Mode хранится в том же виде, в каком его принимает
    /// CLI-тренер: "A".."E".
    /// </summary>
    public sealed class TrainingPluginSettings
    {
        /// <summary>Режим целей обучения: A..E.</summary>
        public string Mode { get; set; } = "D";

        /// <summary>Скорость обучения (lr).</summary>
        public double LearningRate { get; set; } = 0.001;

        /// <summary>Дисконт будущей награды.</summary>
        public double Discount { get; set; } = 0.9;

        /// <summary>Вес атаки (α) в режиме AttackDefenseShaping.</summary>
        public double AttackWeight { get; set; } = 0.4;

        /// <summary>Вес защиты (β) в режиме AttackDefenseShaping.</summary>
        public double DefenseWeight { get; set; } = 0.6;

        /// <summary>Стартовый epsilon исследования.</summary>
        public double Epsilon { get; set; } = 0.3;

        /// <summary>true — decay задан явно (Decay); false — авто-затухание по DecayTargetFraction.</summary>
        public bool DecayExplicit { get; set; } = true;

        /// <summary>Явный коэффициент затухания epsilon (если DecayExplicit).</summary>
        public double Decay { get; set; } = 0.9995;

        /// <summary>Доля партий, за которую epsilon доходит до 0.1 (авто-затухание).</summary>
        public double DecayTargetFraction { get; set; } = 0.85;

        /// <summary>Сид случайной инициализации (0 — случайный).</summary>
        public int Seed { get; set; } = 42;

        /// <summary>Количество партий обучения (0 — бесконечно, до Ctrl+C).</summary>
        public int Games { get; set; } = 10000;

        /// <summary>Размер чанка обучения.</summary>
        public int Chunk { get; set; } = 500;

        /// <summary>Топология сети; пустая строка — значение по умолчанию тренера.</summary>
        public string Topology { get; set; } = "";

        /// <summary>Имя сохраняемой сети (без .json).</summary>
        public string SaveName { get; set; } = "network";

        /// <summary>Показывать демо-партию после каждого чанка.</summary>
        public bool ShowDemo { get; set; } = true;

        /// <summary>Партий warmup в лиге.</summary>
        public int Warmup { get; set; } = 500;

        /// <summary>Сохранять снимок лиги каждые N партий.</summary>
        public int SnapshotEvery { get; set; } = 100;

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