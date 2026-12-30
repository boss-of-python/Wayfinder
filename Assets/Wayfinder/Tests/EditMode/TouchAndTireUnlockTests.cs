using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using Wayfinder.Presentation;
using Wayfinder.Simulation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// The two Unity-side halves of the driving hotfix: a researched tire unlock must survive into the physics
    /// stats, and a pedal must survive a thumb drift without ever surviving a pause (QA Case 15).
    /// </summary>
    public class TouchAndTireUnlockTests
    {
        GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            _go = null;
        }

        [Test]
        public void Controller_KeepsResearchedTireUnlocks()
        {
            _go = new GameObject("Rig");
            _go.AddComponent<Rigidbody>();
            var controller = _go.AddComponent<VehicleController>();

            Assert.IsFalse(controller.MudTiresUnlocked, "a fresh rig has nothing researched");
            controller.SetUnlockedTireSets(true, false, false);
            Assert.IsTrue(controller.MudTiresUnlocked);
            Assert.IsFalse(controller.RockTiresUnlocked);

            controller.SetUnlockedTireSets(true, true, true);
            var stats = controller.ResolvedStats();
            Assert.IsNotNull(stats);
            Assert.IsTrue(stats.MudTiresUnlocked, "the tick must not hardcode the unlocks to false");
            Assert.IsTrue(stats.RockTiresUnlocked);
            Assert.IsTrue(stats.SnowTiresUnlocked);
        }

        [Test]
        public void Pedal_IgnoresPointerExitButStillReleasesOnUpAndDisable()
        {
            _go = new GameObject("Gas");
            var pedal = _go.AddComponent<TouchHoldButton>();
            pedal.releaseOnPointerExit = false;
            int on = 0, off = 0;
            pedal.Changed += value => { if (value) on++; else off++; };

            var data = new PointerEventData(EventSystem.current) { pointerId = 7 };
            pedal.OnPointerDown(data);
            Assert.AreEqual(1, on);

            pedal.OnPointerExit(data);          // thumb drifts off the rectangle
            Assert.AreEqual(0, off, "a drifting thumb must not cut the throttle");

            pedal.OnPointerUp(data);
            Assert.AreEqual(1, off, "lifting the finger always releases");
            Assert.AreEqual(1, on, "and nothing latches");
        }

        [Test]
        public void Pedal_ReleasesOnDisableAndOnPause()
        {
            _go = new GameObject("Brake");
            var pedal = _go.AddComponent<TouchHoldButton>();
            pedal.releaseOnPointerExit = false;
            int off = 0;
            pedal.Changed += value => { if (!value) off++; };

            var data = new PointerEventData(EventSystem.current) { pointerId = 3 };
            pedal.OnPointerDown(data);
            _go.SendMessage("OnApplicationPause", true, SendMessageOptions.RequireReceiver);
            Assert.AreEqual(1, off, "backgrounding the app must drop the throttle");

            pedal.OnPointerDown(data);
            _go.SetActive(false);
            Assert.AreEqual(2, off, "disabling the control releases it");
        }

        [Test]
        public void OrdinaryButton_StillReleasesWhenTheFingerLeaves()
        {
            _go = new GameObject("Left");
            var button = _go.AddComponent<TouchHoldButton>();
            Assert.IsTrue(button.releaseOnPointerExit, "non-pedal controls keep the old behaviour");
            int off = 0;
            button.Changed += value => { if (!value) off++; };

            var data = new PointerEventData(EventSystem.current) { pointerId = 1 };
            button.OnPointerDown(data);
            button.OnPointerExit(data);
            Assert.AreEqual(1, off);
        }
    }
}
