using System;
using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>Storing, overwriting and clearing history by tick.</summary>
    public class RingBufferTests
    {
        [SetUp]
        public void SetUp()
        {
            // Ensure deterministic starting conditions
            FakeNetworkPipe.Clear();
            Time.timeScale = 1f;
        }

        [Test]
        public void RingBuffer_GhostDataProtection()
        {
            var buffer = new RingBuffer<int>(100);
            buffer[0] = 42;
            Assert.IsTrue(buffer.Contains(0));

            buffer[100] = 99; // Overwrites index 0 (100 % 100 = 0)
            Assert.IsFalse(buffer.Contains(0)); // Slot.tick != 0

            Assert.Throws<System.InvalidOperationException>(() => { var _ = buffer[0]; });
        }

        [Test]
        public void RingBuffer_WriteValidation()
        {
            var buffer = new RingBuffer<int>(100);
            buffer[150] = 5; // 150 % 100 = 50
            Assert.IsTrue(buffer.Contains(150)); // Slot.tick == 150
            Assert.IsFalse(buffer.Contains(50)); // Slot.tick != 50
        }

        [Test]
        public void RingBuffer_ClearRange()
        {
            var buffer = new RingBuffer<int>(100);

            // Write some data
            for (uint i = 10; i <= 20; i++)
            {
                buffer[i] = (int)i * 10;
            }

            // Clear range
            buffer.ClearRange(12, 18);

            // Verify cleared ticks are invalid
            Assert.IsTrue(buffer.Contains(10));
            Assert.IsTrue(buffer.Contains(11));
            Assert.IsFalse(buffer.Contains(12));
            Assert.IsFalse(buffer.Contains(15));
            Assert.IsFalse(buffer.Contains(18));
            Assert.IsTrue(buffer.Contains(19));
            Assert.IsTrue(buffer.Contains(20));
        }

        [Test]
        public void RingBuffer_WithStatePayload()
        {
            var buffer = new RingBuffer<StatePayload>(4096);

            var spawnState = new StatePayload
            {
                tick = 0,
                position = Vector2.zero,
                velocity = Vector2.zero,
                confirmedInputTick = 0
            };

            buffer[0] = spawnState;

            Assert.IsTrue(buffer.Contains(0));
            var retrieved = buffer[0];
            Assert.AreEqual(0u, retrieved.tick);
            Assert.AreEqual(Vector2.zero, retrieved.position);
        }

        [Test]
        public void RingBuffer_WithInputPayload()
        {
            var buffer = new RingBuffer<InputPayload>(4096);

            var input = new InputPayload
            {
                tick = 42,
                inputVector = new Vector2(0.5f, 0.3f)
            };

            buffer[42] = input;

            Assert.IsTrue(buffer.Contains(42));
            var retrieved = buffer[42];
            Assert.AreEqual(42u, retrieved.tick);
            Assert.AreEqual(0.5f, retrieved.inputVector.x, 0.0001f);
            Assert.AreEqual(0.3f, retrieved.inputVector.y, 0.0001f);
        }

        [Test]
        public void RingBuffer_Write_OverwriteThenReadOldTick_ThrowsGhostDataException()
        {
            var buffer = new RingBuffer<int>(4);

            // Fill capacity
            for (uint t = 0; t < 4; t++) buffer[t] = (int)t;

            // Overwrite index 0 by writing tick 4 (wrap-around)
            buffer[4] = 4;

            // Contains should report false for the old tick
            Assert.IsFalse(buffer.Contains(0));

            // Accessing old tick 0 should throw ghost-data exception
            Assert.Throws<System.InvalidOperationException>(() => { var v = buffer[0]; });
        }

        [Test]
        public void RingBuffer_Contains_ReturnsFalseAfterWrap()
        {
            var buffer = new RingBuffer<int>(8);

            // Write two ticks spaced by buffer size to force wrap
            buffer[5] = 123;
            Assert.IsTrue(buffer.Contains(5));

            buffer[5 + 8] = 456; // Overwrites slot for tick 5
            Assert.IsFalse(buffer.Contains(5));
        }

        [Test]
        public void RingBuffer_Wraparound_ThrowsGhostDataException()
        {
            var buffer = new DeterministicRollback.Core.RingBuffer<int>(4);

            // Fill capacity
            for (uint t = 0; t < 4; t++) buffer[t] = (int)t;

            // Overwrite index 0 by writing tick 4 (wrap-around)
            buffer[4] = 4;

            // Accessing old tick 0 should throw ghost-data exception
            Assert.Throws<InvalidOperationException>(() => { var v = buffer[0]; });
        }
    }
}
