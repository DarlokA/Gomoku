using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using GomokuGame.AI;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Компактная точная контрольная сумма всех весов и смещений сети.
    /// Эталонные тесты сравнивают состояние сети после каждой партии —
    /// так видно, на какой именно партии поведение разошлось.
    /// </summary>
    internal static class ReferenceHash
    {
        /// <summary>
        /// SHA-256 по всем весам и смещениям в фиксированном порядке
        /// (слои по порядку, в слое — строки весов, затем смещения),
        /// первые 8 байт хеша в hex.
        /// </summary>
        public static string WeightsChecksum(NeuralNetwork network)
        {
            var buffer = new List<byte>();

            for (int layer = 0; layer < network.LayerCount; layer++)
            {
                var l = network.GetLayer(layer);

                for (int r = 0; r < l.OutputSize; r++)
                    for (int c = 0; c < l.InputSize; c++)
                        buffer.AddRange(BitConverter.GetBytes(
                            BitConverter.DoubleToInt64Bits(l.W[r][c])));

                for (int i = 0; i < l.OutputSize; i++)
                    buffer.AddRange(BitConverter.GetBytes(
                        BitConverter.DoubleToInt64Bits(l.B[i])));
            }

            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(buffer.ToArray());

            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }
    }
}
