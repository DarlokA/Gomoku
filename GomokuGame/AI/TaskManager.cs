using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace GomokuGame.AI
{
    /// <summary>
    /// Глобальный (синглтон на процесс) менеджер рабочих потоков.
    ///
    /// Модель как в C++: при старте поднимаются постоянные потоки-воркеры
    /// (по числу логических ядер), которые достают задачи из общей FIFO-очереди.
    /// Новый поток не создаётся ни под какую задачу — очередь задач одна на процесс,
    /// поэтому «драка» за потоки невозможна в принципе: суммарно задачами занято
    /// не больше WorkerCount потоков.
    ///
    /// Синхронизация — «барьер позицией в очереди» (epilogue task):
    ///   1) в очередь кладутся N задач-сегментов (например, оценка свободных клеток);
    ///   2) следом, в КОНЕЦ очереди, кладётся синхронная задача;
    ///   3) FIFO гарантирует: когда воркеры дойдут до синхронной задачи, все сегменты
    ///      уже сняты с исполнения, а счётчик незавершённых сегментов даёт
    ///      гарантию, что они ещё и ЗАВЕРШЕНЫ;
    ///   4) внутри синхронной задачи ставится следующая задача (например, сам ход).
    ///
    /// Чтобы ожидающий не блокировал воркера (иначе вложенный запуск дал бы дедлок),
    /// поток, ждущий барьер, не спит, а сам обслуживает очередь — выполняет чужие
    /// задачи, пока барьер не закроется. Прогресс гарантирован на любом уровне вложенности.
    /// </summary>
    public sealed class TaskManager
    {
        /// <summary>Единственный экземпляр на процесс.</summary>
        public static TaskManager Instance { get; } = new TaskManager(DefaultWorkerCount);

        private const int IdleWaitMs = 25;

        private readonly object _sync = new object();
        private readonly Queue<Job> _queue = new Queue<Job>();

        private Thread[] _workers = Array.Empty<Thread>();
        private int _workerCount;
        private bool _stopped;

        /// <summary>Число задач, снятых с исполнения, но ещё не завершённых.</summary>
        private int _running;

        /// <summary>Число задач, выполненных воркерами (для диагностики).</summary>
        private long _completedJobs;

        /// <summary>
        /// Номер дорожки текущего потока СО СМЕЩЕНИЕМ +1. 0 означает «не воркер».
        /// Смещение нужно потому, что [ThreadStatic] нельзя инициализировать значением
        /// по умолчанию -1, а дорожка 0 — реальный воркер, который нельзя путать с
        /// внешним потоком.
        /// </summary>
        [ThreadStatic] private static int t_laneIdPlusOne;

        private TaskManager(int workerCount)
        {
            _workerCount = workerCount;
            StartWorkers(workerCount);
        }

        private static int DefaultWorkerCount =>
            Math.Max(1, Environment.ProcessorCount);

        /// <summary>Номер дорожки текущего потока (-1 — внешний поток, не из пула).</summary>
        public static int CurrentLane => t_laneIdPlusOne - 1;

        /// <summary>true, если вызов из потока пула (воркера). Только они исполняют задачи.</summary>
        public static bool IsWorkerThread => t_laneIdPlusOne != 0;

        /// <summary>Число воркеров (логических ядер, выделяемых под расчёты).</summary>
        public int WorkerCount
        {
            get { lock (_sync) return _workerCount; }
        }

        /// <summary>Глубина очереди (для диагностики).</summary>
        public int PendingJobs
        {
            get { lock (_sync) return _queue.Count; }
        }

        /// <summary>Суммарно выполнено задач (для диагностики).</summary>
        public long CompletedJobs => Interlocked.Read(ref _completedJobs);

        /// <summary>
        /// Меняет размер пула. Вызывать до начала активных расчётов
        /// (из Main тренера, сразу после разбора аргументов threads:N).
        /// </summary>
        public void Configure(int workerCount)
        {
            if (workerCount <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(workerCount), "Число рабочих потоков должно быть больше нуля.");

            Thread[]? old = null;
            lock (_sync)
            {
                if (workerCount == _workerCount && _workers != null && _workers.Length == workerCount) return;

                _stopped = true;
                old = _workers;
                Monitor.PulseAll(_sync);
            }

            if (old != null)
                foreach (var w in old)
                    if (w != null && w != Thread.CurrentThread) w.Join();

            lock (_sync)
            {
                _stopped = false;
                _workerCount = workerCount;
                _workers = new Thread[workerCount];
            }

            StartWorkers(workerCount);
        }

        /// <summary>
        /// Ставит задачу в конец общей очереди (fire-and-forget).
        /// </summary>
        public void Post(Action task)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));
            Enqueue(new Job(task, barrier: null));
        }

        // ==================== БАРЬЕР ====================

        /// <summary>
        /// Выполнить count задач (индексы 0..count-1) и дождаться всех.
        ///
        /// Внутри: count сегментов + синхронная задача в конец очереди.
        /// Контракт: задачи исполняют ТОЛЬКО потоки пула (WorkerCount штук).
        /// Вызывающий поток задачу не исполняет никогда:
        /// — внешний поток просто ждёт закрытия барьера;
        /// — поток пула, ожидая барьер, помогает другим барьерам, дренируя очередь
        ///   (это не нарушает лимит: исполнители те же WorkerCount потоков).
        /// Исключение любой задачи пробрасывается вызывающему.
        /// </summary>
        public void Run(int count, Action<int> body)
        {
            if (body == null) throw new ArgumentNullException(nameof(body));
            if (count <= 0) return;

            var barrier = new Barrier(count);

            for (int i = 0; i < count; i++)
            {
                int index = i;
                Enqueue(new Job(() =>
                {
                    try { body(index); }
                    catch (Exception ex) { barrier.Fail(ex); }
                    finally { barrier.CompleteSegment(); }
                }, barrier));
            }

            // Синхронная задача — в конец очереди, сразу за сегментами.
            Enqueue(new Job(() => barrier.TryFinish(this, onDone: null), barrier));

            WaitForBarrier(barrier);
            barrier.Rethrow();
        }

        /// <summary>
        /// Немедленная (неблокирующая) версия барьера: сегменты + синхронная задача,
        /// внутри которой выполняется onDone. Возврат из метода — только постановка
        /// задач в очередь, ожидание не выполняется.
        /// </summary>
        public void RunAsync(int count, Action<int> body, Action onDone)
        {
            if (body == null) throw new ArgumentNullException(nameof(body));
            if (onDone == null) throw new ArgumentNullException(nameof(onDone));

            if (count <= 0)
            {
                // Тот же контракт: onDone исполняет поток пула, а не вызывающий.
                Post(onDone);
                return;
            }

            var barrier = new Barrier(count);

            for (int i = 0; i < count; i++)
            {
                int index = i;
                Enqueue(new Job(() =>
                {
                    try { body(index); }
                    catch (Exception ex) { barrier.Fail(ex); }
                    finally { barrier.CompleteSegment(); }
                }, barrier));
            }

            // Синхронная задача в конец очереди. Она НЕ запускает onDone сразу:
            // сначала убеждается, что все сегменты реально завершены (_pending == 0),
            // иначе перекладывает себя в конец очереди. onDone вызывается ровно один раз
            // и только после закрытия барьера — раньше продолжение стартовать не может.
            Enqueue(new Job(() => barrier.TryFinish(this, onDone), barrier));
        }

        // ==================== внутреннее ====================

        private void StartWorkers(int workerCount)
        {
            var workers = new Thread[workerCount];
            for (int i = 0; i < workerCount; i++)
            {
                int id = i;
                var t = new Thread(() => WorkerLoop(id))
                {
                    IsBackground = true,
                    Name = $"TaskManager.Worker.{id}",
                    Priority = ThreadPriority.Normal
                };
                workers[i] = t;
                t.Start();
            }

            lock (_sync) _workers = workers;
        }

        private void WorkerLoop(int laneId)
        {
            // Смещение +1: 0 зарезервировано под «не воркер» (см. t_laneIdPlusOne).
            t_laneIdPlusOne = laneId + 1;

            while (true)
            {
                Job? job = null;

                lock (_sync)
                {
                    while (!_stopped && _queue.Count == 0)
                        Monitor.Wait(_sync, IdleWaitMs);

                    if (_stopped && _queue.Count == 0) return;

                    if (_queue.Count > 0)
                    {
                        job = _queue.Dequeue();
                        _running++;
                    }
                }

                if (job == null) continue;

                try { job.Body(); }
                catch
                {
                    // Ошибки задач обрабатывает сам барьер; сюда попадать не должны.
                }
                finally
                {
                    Interlocked.Increment(ref _completedJobs);
                    lock (_sync)
                    {
                        _running--;
                        Monitor.PulseAll(_sync);
                    }
                }
            }
        }

        private void Enqueue(Job job)
        {
            bool runInline = false;

            lock (_sync)
            {
                if (_stopped)
                {
                    // Менеджер останавливается — задачу в очередь уже не положить.
                    // Выполняем её на месте (но вне блокировки, см. ниже), чтобы не
                    // потерять работу: например, закрытие барьера при сворачивании.
                    runInline = true;
                    _running++;
                }
                else
                {
                    _queue.Enqueue(job);
                    Monitor.Pulse(_sync);
                }
            }

            if (!runInline) return;

            try { job.Body(); }
            finally
            {
                Interlocked.Increment(ref _completedJobs);
                lock (_sync)
                {
                    _running--;
                    Monitor.PulseAll(_sync);
                }
            }
        }

        /// <summary>
        /// Извлечь и выполнить одну задачу из очереди, если она там есть.
        /// Возвращает true, если задача была выполнена.
        /// </summary>
        private bool ExecuteOneQueuedJob()
        {
            Job? job = null;

            lock (_sync)
            {
                if (_queue.Count > 0)
                {
                    job = _queue.Dequeue();
                    _running++;
                }
            }

            if (job == null) return false;

            try { job.Body(); }
            finally
            {
                Interlocked.Increment(ref _completedJobs);
                lock (_sync)
                {
                    _running--;
                    Monitor.PulseAll(_sync);
                }
            }

            return true;
        }

        /// <summary>
        /// Ожидание закрытия барьера.
        /// Поток пула при ожидании дренирует общую очередь — иначе вложенный запуск
        /// из воркера мог бы дождаться дедлока (все воркеры спят, задачи стоят).
        /// Внешний поток очередь не обслуживает и задач не исполняет: инвариант
        /// «не больше WorkerCount исполнителей» плюс «внешний поток ничего не считает».
        /// </summary>
        private void WaitForBarrier(Barrier barrier)
        {
            if (IsWorkerThread)
            {
                while (!barrier.IsFinished)
                {
                    if (ExecuteOneQueuedJob()) continue;

                    lock (_sync)
                    {
                        if (!barrier.IsFinished && _queue.Count == 0)
                            Monitor.Wait(_sync, IdleWaitMs);
                    }
                }
            }
            else
            {
                while (!barrier.Wait(IdleWaitMs))
                {
                    // Пусто: ждём дальше. Воркеры закроют барьер сами.
                }
            }
        }

        /// <summary>Остановка воркеров (используется в тестах и при завершении процесса).</summary>
        public void Shutdown()
        {
            lock (_sync)
            {
                _stopped = true;
                Monitor.PulseAll(_sync);
            }
        }

        private sealed class Job
        {
            public readonly Action Body;
            public readonly Barrier? Barrier;
            public Job(Action body, Barrier? barrier) { Body = body; Barrier = barrier; }
        }

        /// <summary>
        /// Барьер «все сегменты завершены». Закрытие выполняет синхронная задача,
        /// но только когда счётчик незавершённых сегментов обнулился; если она
        /// добралась до исполнения раньше — перекладывается в конец очереди.
        /// </summary>
        private sealed class Barrier
        {
            private int _pending;
            private Exception? _error;
            private readonly ManualResetEventSlim _done = new ManualResetEventSlim(false);

            public Barrier(int segments) { _pending = segments; }

            public bool IsFinished => _done.IsSet;

            public void CompleteSegment()
            {
                Interlocked.Decrement(ref _pending);
            }

            public void Fail(Exception ex)
            {
                Interlocked.CompareExchange(ref _error, ex, null);
            }

            /// <summary>
            /// Вызывается из синхронной задачи, снятой с конца очереди. Если все сегменты
            /// завершены (_pending == 0), закрывает барьер и запускает продолжение onDone
            /// ровно один раз. Иначе перекладывает себя в конец очереди — продолжение
            /// не может стартовать, пока сегменты ещё исполняются.
            /// </summary>
            public void TryFinish(TaskManager manager, Action? onDone)
            {
                if (Volatile.Read(ref _pending) == 0)
                {
                    // Ровно один раз: эта задача перекладывает себя только когда _pending != 0,
                    // поэтому в момент _pending == 0 существует ровно одна её копия.
                    _done.Set();
                    try { onDone?.Invoke(); }
                    catch (Exception ex) { Fail(ex); }
                    return;
                }

                // Сегменты ещё исполняются — возвращаем себя в конец очереди.
                manager.Enqueue(new Job(() => TryFinish(manager, onDone), this));
            }

            /// <summary>
            /// Ждёт закрытия барьера с таймаутом. Возвращает true, если барьер закрыт.
            /// </summary>
            public bool Wait(int timeoutMs) => _done.Wait(timeoutMs);

            public void Rethrow()
            {
                var error = _error;
                if (error != null)
                    ExceptionDispatchInfo.Capture(error).Throw();
            }
        }
    }
}
