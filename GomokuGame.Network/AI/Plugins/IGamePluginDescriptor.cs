using System.Collections.Generic;

namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Описание игрового плагина для UI и загрузчика: имя, поддержка сетей,
    /// список доступных плагину сетей и создание экземпляра плагина для игры.
    ///
    /// Плагин — отдельная сборка (DLL) в папке <c>Deploy\Plugins</c>, которую
    /// приложение загружает в рантайме (<c>Assembly.LoadFrom</c>). Загрузчик
    /// (<c>PluginLoader</c>) сканирует папку, находит все типы, реализующие
    /// этот интерфейс, и показывает их в UI.
    ///
    /// Разделение ролей:
    /// - <see cref="IGamePluginDescriptor"/> — ВНЕШНИЙ контракт (что UI и
    ///   загрузчик знают о плагине): имя, сети, создание экземпляра;
    /// - <see cref="IGamePlugin"/> — ВНУТРЕННИЙ контракт (как плагин играет:
    ///   <see cref="IMovePlugin.ChooseMove"/> + <see cref="IGamePlugin.LearnFromGame"/>).
    ///
    /// Плагин может работать с сетями (<see cref="HasNetworks"/> = true):
    /// тогда UI выбирает конкретную сеть внутри плагина, а плагин хранит
    /// свои сети в <c>Документы\My Games\GomokuGame\[Имя плагина]\</c>.
    /// Плагин без сетей (правиловый бот) <see cref="HasNetworks"/> = false —
    /// в UI сеть для него не выбирается.
    /// </summary>
    public interface IGamePluginDescriptor
    {
        /// <summary>
        /// Имя плагина. Одновременно совпадает с именем папки, где плагин
        /// хранит свои сети (<c>...\GomokuGame\[Имя]\</c>).
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Плагин работает с нейросетями — в UI можно выбрать конкретную сеть
        /// внутри плагина. У правилового бота — false.
        /// </summary>
        bool HasNetworks { get; }

        /// <summary>
        /// Имена сетей, доступных этому плагину (без расширения). Пустой
        /// список, если плагин не работает с сетями (<see cref="HasNetworks"/> = false).
        /// </summary>
        IReadOnlyList<string> GetAvailableNetworks();

        /// <summary>
        /// Создать экземпляр плагина для игры.
        /// </summary>
        /// <param name="networkName">
        /// Имя сети внутри плагина. Учитывается только при
        /// <see cref="HasNetworks"/> = true; для плагина без сетей игнорируется.
        /// </param>
        IGamePlugin CreatePlugin(string? networkName);

        /// <summary>
        /// Сохранить состояние плагина (например, обученную сеть) в его
        /// хранилище. Вызывается после партии/обучения. Для плагинов без
        /// сохраняемого состояния — пустая реализация по умолчанию.
        /// </summary>
        /// <param name="plugin">Экземпляр, созданный этим дескриптором.</param>
        /// <param name="networkName">Сеть, с которой создан плагин (если есть).</param>
        void SavePlugin(IGamePlugin plugin, string? networkName) { }
    }
}