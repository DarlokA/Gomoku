namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Игровой контракт плагина: плагин умеет играть — выбирать ход по полю
    /// только для чтения (<see cref="IMovePlugin.ChooseMove"/>).
    ///
    /// Это ОДИН из двух интерфейсов API плагина:
    /// - <see cref="IGamePlugin"/> — игра (обязателен для любого плагина);
    /// - <see cref="ITrainingPlugin"/> — обучение (только у плагинов,
    ///   которые умеют учиться; признак в дескрипторе —
    ///   <c>IGamePluginDescriptor.SupportsTraining</c>).
    ///
    /// При обучении могут использоваться ОБА интерфейса: партии играет
    /// <see cref="IGamePlugin"/> (выбор хода), а учится <see cref="ITrainingPlugin"/>
    /// (настройки обучения, буфер критичных семплов, LearnFromGame).
    /// Правиловый бот реализует только этот интерфейс — обучения у него нет.
    ///
    /// Движок (GameSession/MainViewModel) оперирует только правилами игры,
    /// легальностью, ε-greedy и нейтральной записью партии — не знает
    /// ничего про сеть, состояния и режимы обучения.
    /// </summary>
    public interface IGamePlugin : IMovePlugin
    {
    }
}