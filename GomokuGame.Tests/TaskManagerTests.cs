using GomokuGame.AI;
using System;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    [TestClass]
    [DoNotParallelize] // счётчик активных потоков имеет смысл только при эксклюзивном пуле
    public class TaskManagerTests
    {
        [TestMethod]
        public void Run_ExecutesAllTasks()
        {
            const int count = 200;
            var seen = new int[count];

            TaskManager.Instance.Run(count, i => Interlocked.Increment(ref seen[i]));

            for (int i = 0; i < count; i++)
                Assert.AreEqual(1, seen[i]);
        }

        [TestMethod]
        public void Run_UsesAtMostWorkerCountThreads()
        {
            int workerCount = TaskManager.Instance.WorkerCount;
            int active = 0;
            int maxActive = 0;
            int done = 0;

            TaskManager.Instance.Run(workerCount * 4, _ =>
            {
                int now = Interlocked.Increment(ref active);
                int prev;
                do
                {
                    prev = maxActive;
                    if (now <= prev) break;
                } while (Interlocked.CompareExchange(ref maxActive, now, prev) != prev);

                Thread.Sleep(5);
                Interlocked.Decrement(ref active);
                Interlocked.Increment(ref done);
            });

            Assert.AreEqual(workerCount * 4, done);
            // WorkerCount воркеров + вызывающий поток, который сам обслуживает очередь
            // во время ожидания барьера (help-out), иначе был бы дедлок.
            Assert.IsTrue(maxActive <= workerCount + 1, $"maxActive={maxActive} > workerCount+1={workerCount + 1}");
        }

        [TestMethod]
        public void Run_PropagatesException()
        {
            var ex = Assert.ThrowsException<InvalidOperationException>(() =>
                TaskManager.Instance.Run(10, i =>
                {
                    if (i == 5) throw new InvalidOperationException("boom");
                }));

            Assert.AreEqual("boom", ex.Message);
        }

        [TestMethod]
        public void Run_Nested_DoesNotDeadlock()
        {
            const int outer = 8;
            const int inner = 16;
            var hits = new int[outer * inner];

            // Таймаут-страж, чтобы дедлок не повесил тесты навсегда.
            var done = new ManualResetEventSlim(false);
            Exception? error = null;

            var t = new Thread(() =>
            {
                try
                {
                    TaskManager.Instance.Run(outer, o =>
                    {
                        TaskManager.Instance.Run(inner, i =>
                        {
                            Interlocked.Increment(ref hits[o * inner + i]);
                        });
                    });
                }
                catch (Exception ex) { error = ex; }
                finally { done.Set(); }
            })
            { IsBackground = true };

            t.Start();
            Assert.IsTrue(done.Wait(TimeSpan.FromSeconds(30)), "Вложенный Run завис (дедлок).");
            Assert.IsNull(error);

            for (int i = 0; i < hits.Length; i++)
                Assert.AreEqual(1, hits[i]);
        }

        [TestMethod]
        public void Run_BarrierGuaranteesAllSegmentsCompleted()
        {
            // Проверяем свойство из задания: когда синхронная задача после сегментов
            // срабатывает, все сегменты уже завершены.
            const int count = 64;
            var finished = new int[count];

            TaskManager.Instance.Run(count, i =>
            {
                Thread.Sleep(i % 3);
                Volatile.Write(ref finished[i], 1);
            });

            for (int i = 0; i < count; i++)
                Assert.AreEqual(1, Volatile.Read(ref finished[i]));
        }

        [TestMethod]
        public void RunAsync_ContinuationSeesAllSegments_AndRunsExactlyOnce()
        {
            // Ловит гонку: синхронизирующая задача (continuation) не должна стартовать,
            // пока не завершены все сегменты, и должна выполниться ровно один раз.
            const int count = 48;
            var finished = new int[count];
            int continuationRuns = 0;
            int sawUnfinished = 0;
            var continuationDone = new ManualResetEventSlim(false);

            TaskManager.Instance.RunAsync(
                count,
                i =>
                {
                    // Заметная задержка: синхронная задача гарантированно «догонит»
                    // ещё не завершившиеся сегменты, если проверка _pending отсутствует.
                    Thread.Sleep(20 + (i % 5) * 10);
                    Volatile.Write(ref finished[i], 1);
                },
                () =>
                {
                    Interlocked.Increment(ref continuationRuns);
                    for (int i = 0; i < count; i++)
                        if (Volatile.Read(ref finished[i]) != 1)
                            Interlocked.Increment(ref sawUnfinished);
                    continuationDone.Set();
                });

            Assert.IsTrue(continuationDone.Wait(TimeSpan.FromSeconds(30)),
                "Продолжение не выполнилось (потеря барьера).");

            // Продолжение не должно было увидеть незавершённых сегментов.
            Assert.AreEqual(0, sawUnfinished, "Продолжение стартовало раньше завершения сегментов.");
            // Ровно один запуск.
            Assert.AreEqual(1, Volatile.Read(ref continuationRuns));

            // И после всего все сегменты точно завершены.
            for (int i = 0; i < count; i++)
                Assert.AreEqual(1, Volatile.Read(ref finished[i]));
        }
    }
}