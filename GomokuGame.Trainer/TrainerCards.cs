using System.Text.Json;
using GomokuGame.AI.Plugins;
using GomokuGame.Services;

namespace GomokuGame.Trainer
{
    /// <summary>
    /// Карточка режима обучения: буква режима (A–E), имя плагина и его сети.
    /// Нужна внешним агентам (LocalTrainAgent), которые собирают командную
    /// строку тренера по-человечески: пользователь говорит «режим A» или
    /// «сеть B», а тренеру нужны <c>plugin:&lt;Имя&gt;</c> и, для соперника,
    /// <c>opponentnetwork:&lt;Имя&gt;</c>.
    /// </summary>
    public sealed record TrainingModeCard(
        string Letter,
        string PluginName,
        bool CanTrain,
        bool HasNetworks,
        IReadOnlyList<string> Networks,
        bool DefaultNetworkExists);

    /// <summary>
    /// Описание плагина-соперника: сети есть или нет (бот).
    /// </summary>
    public sealed record OpponentCard(
        string PluginName,
        bool HasNetworks,
        bool IsBot,
        IReadOnlyList<string> Networks,
        string? DefaultNetwork);

    /// <summary>
    /// Описание одной сохранённой сети в КОРНЕ хранилища
    /// <c>Документы\My Games\GomokuGame</c> — legacy-файлы, сохранённые
    /// тренером до разделения хранилища по плагинам. Новые сети тренер
    /// пишет в папки плагинов (<c>networks[]</c> у режимов и соперников);
    /// продолжение обучения (<c>save:</c>) теперь ищется в папке плагина.
    /// </summary>
    public sealed record SavedNetworkCard(string Name, bool Exists);

    /// <summary>
    /// Полная карта запуска обучения: режимы A–E, плагины-соперники,
    /// сохранённые сети, доступные алгоритмы и путь кexe тренера.
    /// </summary>
    public sealed record TrainerCardSet(
        IReadOnlyList<TrainingModeCard> Modes,
        IReadOnlyList<OpponentCard> Opponents,
        IReadOnlyList<SavedNetworkCard> Networks,
        IReadOnlyList<string> Algorithms,
        string? TrainerPath,
        string NetworksDirectory,
        string PluginsDirectory);

    /// <summary>
    /// Строит карту того, чем можно запустить обучение. Источник имён —
    /// сам <see cref="PluginLoader"/> (реальные DLL из <c>Deploy\Plugins</c>),
    /// поэтому карта не устаревает при добавлении нового плагина.
    ///
    /// Буквы режимов (A–E) — исторический порядок режимов обучения; тренер
    /// выбирает режим плагином (<c>plugin:</c>), а не буквой, поэтому
    /// соответствие задаётся здесь, в одном месте.
    /// </summary>
    public static class TrainerCards
    {
        /// <summary>
        /// Соответствие буквы режима и имени плагина. Плагина может не быть в
        /// сборке — тогда карточка попадёт в карту с <see cref="TrainingModeCard.CanTrain"/> = false.
        /// </summary>
        private static readonly (string Letter, string Plugin, string Hint)[] ModeMap =
        {
            ("A", "LineLengthOnly", "награда за длину линии, исход партии не важен"),
            ("B", "DiscountedOutcome", "награда — дисконт от исхода партии"),
            ("C", "DiscountedWithShaping", "дисконт + shaping за длину линии (по умолчанию)"),
            ("D", "AttackDefenseShaping", "дисконт + shaping за атаку/защиту"),
            ("E", "LocalTactical", "локальная тактическая оценка хода"),
            ("F", "OutcomeCorrection", "вознаграждение только за победу, коррекция e_t = y_t − y1_t"),
            ("G", "TdOutcome", "Q-сеть: вся доска → оценка каждой клетки, TD-цель (γ=0.95, α=0.3)"),
            ("H", "WinnerMoves", "GradeMain-сеть: обучение по завершению партии на ходах победителя (0.5→1.0) + отрицательные (0.0)"),
        };

        /// <summary>Алгоритмы обучения, которые понимает тренер.</summary>
        public static IReadOnlyList<string> Algorithms { get; } =
            new[] { "standard", "opponent", "league", "genetic" };

        /// <summary>
        /// Признак служебного файла в хранилище сетей (не сеть). Имена — без
        /// расширения, как в <see cref="PluginNetworkStore.IsReservedFileName"/>.
        /// </summary>
        private static bool IsReserved(string fileNameWithoutExtension) =>
            PluginNetworkStore.IsReservedFileName(fileNameWithoutExtension);

        /// <summary>
        /// Собирает карту по плагинам из <see cref="PluginLoader"/>.
        /// </summary>
        public static TrainerCardSet Build() => Build(null);

        /// <summary>
        /// Собирает карту. Исключения не бросает: недоступные папки дают
        /// пустые списки, чтобы агент получал карту, а не падение.
        /// </summary>
        /// <param name="descriptors">
        /// Явный список дескрипторов (тесты); null — плагины из загрузчика.
        /// </param>
        public static TrainerCardSet Build(IReadOnlyList<IGamePluginDescriptor>? descriptors)
        {
            descriptors ??= SafeLoadPlugins();
            var byName = new Dictionary<string, IGamePluginDescriptor>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in descriptors)
                byName[d.Name] = d;

            var modes = new List<TrainingModeCard>();
            foreach (var (letter, plugin, _) in ModeMap)
            {
                if (!byName.TryGetValue(plugin, out var descriptor))
                {
                    modes.Add(new TrainingModeCard(letter, plugin, false, false,
                        Array.Empty<string>(), false));
                    continue;
                }

                var networks = descriptor.HasNetworks
                    ? SafeNetworks(descriptor)
                    : Array.Empty<string>();

                modes.Add(new TrainingModeCard(
                    letter,
                    descriptor.Name,
                    descriptor.SupportsTraining,
                    descriptor.HasNetworks,
                    networks,
                    networks.Any(n => string.Equals(n, "default", StringComparison.OrdinalIgnoreCase))));
            }

            // Соперник — любой плагин: бот (сетей нет) или плагин с сетями.
            var opponents = descriptors
                .Select(d => new OpponentCard(
                    d.Name,
                    d.HasNetworks,
                    !d.HasNetworks,
                    d.HasNetworks ? SafeNetworks(d) : Array.Empty<string>(),
                    d.HasNetworks ? DefaultNetworkOf(d) : null))
                .OrderBy(o => o.PluginName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new TrainerCardSet(
                modes,
                opponents,
                ReadSavedNetworks(),
                Algorithms,
                ResolveTrainerPath(),
                PluginNetworkStore.RootDirectory,
                PluginLoader.PluginsDirectory);
        }

        private static IReadOnlyList<IGamePluginDescriptor> SafeLoadPlugins()
        {
            try
            {
                return PluginLoader.LoadPlugins();
            }
            catch
            {
                return Array.Empty<IGamePluginDescriptor>();
            }
        }

        private static IReadOnlyList<string> SafeNetworks(IGamePluginDescriptor descriptor)
        {
            try
            {
                return descriptor.GetAvailableNetworks();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        private static string? DefaultNetworkOf(IGamePluginDescriptor descriptor)
        {
            var networks = SafeNetworks(descriptor);
            foreach (var n in networks)
                if (string.Equals(n, "default", StringComparison.OrdinalIgnoreCase))
                    return n;
            return networks.FirstOrDefault();
        }

        /// <summary>
        /// Сети в корне хранилища (legacy-файлы до разделения по плагинам).
        /// Имя — без <c>.json</c>; снимки <c>{имя}_ep{N}.json</c> и служебные
        /// файлы пропускаются. Новые сети тренера лежат в папках плагинов —
        /// см. <c>networks[]</c> у режимов и соперников.
        /// </summary>
        private static IReadOnlyList<SavedNetworkCard> ReadSavedNetworks()
        {
            try
            {
                var dir = PluginNetworkStore.RootDirectory;
                if (!Directory.Exists(dir))
                    return Array.Empty<SavedNetworkCard>();

                var names = new List<SavedNetworkCard>();
                foreach (var file in Directory.GetFiles(dir, "*.json"))
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    if (IsReserved(name) || name.Contains("_ep", StringComparison.OrdinalIgnoreCase))
                        continue;
                    names.Add(new SavedNetworkCard(name, true));
                }

                names.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
                return names;
            }
            catch
            {
                return Array.Empty<SavedNetworkCard>();
            }
        }

        /// <summary>
        /// Путь кexe тренера: рядом с текущей сборкой, иначе первый найденный
        /// в дереве репозитория. Внешнему агенту нужен исполняемый файл, а не dll.
        /// </summary>
        private static string? ResolveTrainerPath()
        {
            try
            {
                var candidate = Path.Combine(AppContext.BaseDirectory, "GomokuGame.Trainer.exe");
                if (File.Exists(candidate)) return candidate;

                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                for (int i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
                {
                    foreach (var found in Directory.GetFiles(
                                 dir.FullName, "GomokuGame.Trainer.exe",
                                 SearchOption.AllDirectories))
                        return found;
                }
            }
            catch
            {
                // Папку не прочитали — агент сам найдёт exe.
            }

            return null;
        }

        /// <summary>Карта в JSON — формат, который читает внешний агент.</summary>
        public static string ToJson(TrainerCardSet cards) =>
            JsonSerializer.Serialize(new
            {
                modes = cards.Modes.Select(m => new
                {
                    letter = m.Letter,
                    plugin = m.PluginName,
                    canTrain = m.CanTrain,
                    hasNetworks = m.HasNetworks,
                    networks = m.Networks,
                    defaultNetwork = m.HasNetworks
                        ? (m.Networks.Any(n => string.Equals(n, "default", StringComparison.OrdinalIgnoreCase))
                            ? "default"
                            : m.Networks.FirstOrDefault())
                        : null,
                }),
                opponents = cards.Opponents.Select(o => new
                {
                    plugin = o.PluginName,
                    isBot = o.IsBot,
                    networks = o.Networks,
                    defaultNetwork = o.DefaultNetwork,
                }),
                networks = cards.Networks.Select(n => n.Name),
                algorithms = cards.Algorithms,
                trainerPath = cards.TrainerPath,
                networksDirectory = cards.NetworksDirectory,
                pluginsDirectory = cards.PluginsDirectory,
            }, new JsonSerializerOptions { WriteIndented = true });
    }
}