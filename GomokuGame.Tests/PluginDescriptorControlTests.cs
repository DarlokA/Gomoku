using System.Reflection;
using GomokuGame.AI.Plugins;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Проверка контракта дескрипторов плагинов: признаки обучения,
    /// пути JSON-настроек и создание контролов настроек (WPF UserControl
    /// из DLL плагина). Тесты STA — WPF-контролы нельзя создавать в MTA.
    ///
    /// DLL берутся напрямую из Deploy\Plugins (поиск вверх от сборки
    /// теста), статическое состояние PluginLoader не трогаем — чтобы не
    /// конфликтовать с параллельными PluginLoaderTests.
    /// </summary>
    [TestClass]
    [DoNotParallelize]
    public class PluginDescriptorControlTests
    {
        private static IReadOnlyList<IGamePluginDescriptor> LoadDescriptors()
        {
            string? pluginsDir = FindPluginsDirectory();
            if (pluginsDir == null)
                Assert.Inconclusive(
                    "Папка плагинов не найдена — соберите решение (Deploy\\Plugins).");

            var descriptors = new List<IGamePluginDescriptor>();
            foreach (string dll in Directory.GetFiles(pluginsDir!, "GomokuGame.Plugins.*.dll"))
            {
                var asm = Assembly.LoadFrom(dll);
                foreach (var type in asm.GetTypes())
                {
                    if (type.IsAbstract || !typeof(IGamePluginDescriptor).IsAssignableFrom(type))
                        continue;
                    if (Activator.CreateInstance(type) is IGamePluginDescriptor descriptor)
                        descriptors.Add(descriptor);
                }
            }

            return descriptors;
        }

        private static string? FindPluginsDirectory()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);

            for (int i = 0; i < 10 && dir != null; i++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "Deploy", "Plugins");
                if (Directory.Exists(candidate))
                    return candidate;
            }

            return null;
        }

        [STATestMethod]
        public void NetworkPlugin_SupportsTraining_And_Has_Both_SettingsControls()
        {
            var net = LoadDescriptors().Single(d => d.Name == "GradeMainNetwork");

            Assert.IsTrue(net.SupportsTraining);
            Assert.IsFalse(string.IsNullOrWhiteSpace(net.TrainingSettingsPath));

            var gameControl = net.CreateGameSettingsControl();
            Assert.IsNotNull(gameControl, "У сетевого плагина есть контрол игровых настроек");
            Assert.IsFalse(string.IsNullOrWhiteSpace(gameControl!.SettingsPath));

            var trainingControl = net.CreateTrainingSettingsControl();
            Assert.IsNotNull(trainingControl, "У сетевого плагина есть контрол настроек обучения");
            Assert.AreEqual(net.TrainingSettingsPath, trainingControl!.SettingsPath);

            // Дефолтные настройки контрола валидны.
            Assert.AreEqual(0, trainingControl.Validate().Count,
                string.Join(" | ", trainingControl.Validate()));
        }

        [STATestMethod]
        public void BotPlugin_DoesNot_Support_Training_Only_Game_SettingsControl()
        {
            var bot = LoadDescriptors().Single(d => d.Name == "ThreatBlockBot");

            Assert.IsFalse(bot.SupportsTraining);
            Assert.IsNull(bot.TrainingSettingsPath);
            Assert.IsNull(bot.CreateTrainingSettingsControl(),
                "У бота нет контрола настроек обучения");

            var gameControl = bot.CreateGameSettingsControl();
            Assert.IsNotNull(gameControl, "У бота есть контрол игровых настроек");
            Assert.IsFalse(string.IsNullOrWhiteSpace(gameControl!.SettingsPath));
            Assert.AreEqual(0, gameControl.Validate().Count,
                string.Join(" | ", gameControl.Validate()));
        }
    }
}