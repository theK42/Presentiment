using System;
using System.Linq;
using Heartwood.Cheats;
using NUnit.Framework;
using UnityEngine;

namespace Presentiment.Tests
{
    public class CheatTests
    {
        [SetUp]
        public void SetUp() => CheatSystem.Clear();

        [TearDown]
        public void TearDown() => CheatSystem.Clear();

        private static string[] Paths() => CheatSystem.All().Select(n => n.Path).ToArray();

        [Test]
        public void NestedCategoriesGivePaths()
        {
            CheatSystem.Add(m => m.Category("A", a => a.Category("B", b => b.Cheat("C", () => { }))));
            CheatSystem.Add(m => m.Category("A", a => a.Cheat("D", () => { })));
            CollectionAssert.AreEqual(new[] { "A", "A/B", "A/B/C", "A/D" }, Paths());
        }

        [Test]
        public void ContextIsReadEachTimeAndEmptyCategoriesAreHidden()
        {
            var inBattle = false;
            CheatSystem.Add(m => m.Category("Battle", b =>
            {
                if (inBattle) b.Cheat("Win", () => { });
            }));
            CollectionAssert.IsEmpty(Paths());
            inBattle = true;
            CollectionAssert.AreEqual(new[] { "Battle", "Battle/Win" }, Paths());
        }

        [Test]
        public void ToggleShowsItsStateAndFlips()
        {
            var on = false;
            CheatSystem.Add(m => m.Toggle("God", () => on, v => on = v));
            Assert.AreEqual("God: Off", CheatSystem.Find("God").Label);
            Assert.AreEqual(CheatMenu.OffColor, CheatSystem.Find("God").Color);

            CheatSystem.Run("god");
            Assert.AreEqual("God: On", CheatSystem.Find("God").Label);
            Assert.AreEqual(CheatMenu.OnColor, CheatSystem.Find("God").Color);

            CheatSystem.Run("God", "off");
            Assert.IsFalse(on);
            Assert.Throws<ArgumentException>(() => CheatSystem.Run("God", "maybe"));
        }

        [Test]
        public void ChoiceRunsByOptionName()
        {
            var picked = 0;
            CheatSystem.Add(m => m.Choose("Level", new[] { 1, 2, 3 }, v => picked = v, v => $"Level {v}"));
            CheatSystem.Run("Level", "level 2");
            Assert.AreEqual(2, picked);
            Assert.Throws<ArgumentException>(() => CheatSystem.Run("Level", "Level 9"));
        }

        [Test]
        public void CustomRunsFromArguments()
        {
            string[] got = null;
            CheatSystem.Add(m => m.Custom("Give", () => { }, args => got = args, "item count"));
            CheatSystem.Run("Give", "sword 3");
            CollectionAssert.AreEqual(new[] { "sword", "3" }, got);
        }

        [Test]
        public void DuplicateNamesAreRejected()
        {
            var checkedIt = false;
            CheatSystem.Add(m =>
            {
                m.Cheat("A", () => { });
                Assert.Throws<InvalidOperationException>(() => m.Cheat("a", () => { }));
                checkedIt = true;
            });
            CheatSystem.Build();
            Assert.IsTrue(checkedIt);
        }

        [Test]
        public void FaceDownFiresOncePerFlip()
        {
            var detector = new FaceDownDetector(0.5f);
            var down = new Vector3(0f, 0f, 1f);
            var up = new Vector3(0f, 0f, -1f);
            int Fire(Vector3 reading, int steps) =>
                Enumerable.Range(0, steps).Count(_ => detector.Step(reading, 0.1f));

            Assert.AreEqual(0, Fire(down, 4));
            Assert.AreEqual(0, Fire(up, 1));
            Assert.AreEqual(1, Fire(down, 30));
            Assert.AreEqual(0, Fire(up, 1));
            Assert.AreEqual(1, Fire(down, 6));
        }
    }
}
