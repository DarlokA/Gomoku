using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GomokuGame.AI.Plugins;

namespace GomokuGame.Services
{
    /// <summary>
    /// Загрузчик игровых плагинов из папки установки <c>Deploy\Plugins</c>.
    ///
    /// Плагин — отдельная сборка (DLL), реализующая <see cref="IGamePluginDescriptor"/>.
    /// Загрузчик сканирует папку плагинов, грузит каждую DLL через
    /// <see cref="Assembly.LoadFrom(string)"/> и находит все конкретные типы,
    /// реализующие дескриптор. Результат кэшируется (одновременно плагинов
    /// может быть загружено два — за X и за O — это два экземпляра, выбранных
    /// из одного и того же списка).
    ///
    /// Зависимости плагинов (например, <c>GomokuGame.Network.dll</c>)
    /// разрешаются из папки приложения через <c>AssemblyResolve</c>: плагин
    /// ссылается на контракт, который уже загружен вместе с приложением.
    /// </summary>
    public static class PluginLoader
    {
        /// <summary>
        /// Папка плагинов. По умолчанию — <c>Plugins</c> рядом с исполняемым
        /// файлом (в конфигурации Deploy это <c>Deploy\Plugins</c>).
        /// Задаётся до первого <see cref="LoadPlugins"/> (например, в тестах).
        /// </summary>
        public static string PluginsDirectory { get; set; } =
            Path.Combine(AppContext.BaseDirectory, "Plugins");

        private static List<IGamePluginDescriptor>? _cache;
        private static bool _resolveHooked;

        /// <summary>
        /// Диагностика последней загрузки: почему какие-то DLL не дали
        /// дескрипторов (исключение при загрузке/создании). Пустой список,
        /// если всё загрузилось без ошибок. Полезно для UI/отладки.
        /// </summary>
        public static IReadOnlyList<string> LastErrors { get; private set; } = Array.Empty<string>();

        /// <summary>
        /// Список загруженных описаний плагинов (отсортирован по имени).
        /// Пустой список, если папка плагинов отсутствует или DLL не читаются —
        /// загрузчик не роняет приложение.
        /// </summary>
        public static IReadOnlyList<IGamePluginDescriptor> LoadPlugins()
        {
            if (_cache != null)
                return _cache;

            EnsureResolveHook();

            var result = new List<IGamePluginDescriptor>();
            var errors = new List<string>();
            var dir = PluginsDirectory;

            if (Directory.Exists(dir))
            {
                foreach (var dll in Directory.GetFiles(dir, "*.dll"))
                {
                    try
                    {
                        var asm = Assembly.LoadFrom(dll);

                        foreach (var type in SafeGetTypes(asm, dll, errors))
                        {
                            if (!typeof(IGamePluginDescriptor).IsAssignableFrom(type))
                                continue;
                            if (type.IsInterface || type.IsAbstract)
                                continue;

                            if (Activator.CreateInstance(type) is IGamePluginDescriptor descriptor)
                                result.Add(descriptor);
                        }
                    }
                    catch (Exception ex)
                    {
                        // Нечитаемая DLL / исключение в конструкторе — пропускаем.
                        errors.Add($"{Path.GetFileName(dll)}: {ex.GetType().Name}: {ex.Message}");
                    }
                }
            }
            else
            {
                errors.Add($"Папка плагинов не найдена: {dir}");
            }

            // Стабильная сортировка по имени плагина.
            var sorted = result
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            _cache = sorted;
            LastErrors = errors;
            return sorted;
        }

        /// <summary>Сбросить кэш (перезагрузить плагины с диска).</summary>
        public static void Refresh() => _cache = null;

        /// <summary>
        /// Найти дескриптор плагина по имени (для выбора в UI / тестах).
        /// Null, если плагин с таким именем не загружен.
        /// </summary>
        public static IGamePluginDescriptor? FindPlugin(string name) =>
            LoadPlugins().FirstOrDefault(d =>
                string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Разрешение зависимостей плагинов: если сборка не найдена автоматически,
        /// ищем её в папке приложения (рядом с exe). Так плагин, ссылающийся на
        /// GomokuGame.Network, получает уже загруженную из приложения копию.
        /// </summary>
        private static void EnsureResolveHook()
        {
            if (_resolveHooked) return;
            _resolveHooked = true;

            System.AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
        }

        private static Assembly? OnAssemblyResolve(object? sender, ResolveEventArgs args)
        {
            var simpleName = new AssemblyName(args.Name).Name;
            if (string.IsNullOrEmpty(simpleName)) return null;

            // 1. Уже загруженная сборка (контракт GomokuGame.Network и т.п.).
            var loaded = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a =>
                    string.Equals(a.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase));
            if (loaded != null) return loaded;

            // 2. Файл рядом с приложением.
            var candidate = Path.Combine(AppContext.BaseDirectory, simpleName + ".dll");
            if (File.Exists(candidate))
            {
                try { return Assembly.LoadFrom(candidate); }
                catch { /* не удаётся — вернём null */ }
            }

            return null;
        }

        private static IEnumerable<Type> SafeGetTypes(
            Assembly asm, string dll, List<string> errors)
        {
            try { return asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex)
            {
                // Частично загружаемый тип — берём те, что удалось.
                var loaderMessages = ex.LoaderExceptions
                    .Where(e => e != null)
                    .Select(e => e!.GetType().Name + ": " + e.Message)
                    .Distinct()
                    .ToList();
                errors.Add($"{Path.GetFileName(dll)} (частичная загрузка типов): " +
                           string.Join(" | ", loaderMessages));
                return ex.Types.Where(t => t != null)!;
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(dll)}: {ex.GetType().Name}: {ex.Message}");
                return Array.Empty<Type>();
            }
        }
    }
}