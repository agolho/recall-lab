using System.Collections;
using System.Reflection;
using NUnit.Framework;
using RecallLab.Engine;
using RecallLab.Presentation;
using UnityEngine;
using UnityEngine.TestTools;

namespace RecallLab.Tests
{
    /// <summary>
    /// Leaving recall must hand live play back in a usable state. Regression: stopping a replay
    /// mid-coroutine left the player "busy", and the Spin button did nothing afterwards.
    /// </summary>
    public class RecallThenSpinTests
    {
        const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        App _app;

        T Get<T>(string field) => (T)typeof(App).GetField(field, F).GetValue(_app);
        void Call(string method, params object[] args) => typeof(App).GetMethod(method, F).Invoke(_app, args);
        RoundPlayer Player => Get<RoundPlayer>("_player");
        Ledger Ledger => Get<Ledger>("_ledger");

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _app = Object.FindAnyObjectByType<App>();
            if (!_app) _app = new GameObject("RecallLab").AddComponent<App>();
            yield return null; yield return null;   // let Start build the UI and seed the demo rounds
            Time.timeScale = 1f;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(_app.gameObject);
            yield return null;
        }

        IEnumerator SpinAndWait()
        {
            int before = Ledger.Entries.Count;
            Call("OnSpin");
            Assert.AreEqual(before + 1, Ledger.Entries.Count, "Spin was ignored");
            Player.Speed = 8f;   // keep the test quick
            float t = 0;
            while (Player.Busy && t < 30f) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.IsFalse(Player.Busy, "live round never finished");
        }

        IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        [UnityTest]
        public IEnumerator SpinRecallBackSpin()
        {
            yield return SpinAndWait();
            Call("SetRecall", true);
            yield return Frames(10);
            Call("SetRecall", false);
            yield return SpinAndWait();
            yield return SpinAndWait();
        }

        [UnityTest]
        public IEnumerator BackImmediatelyMidReplay()
        {
            Call("SetRecall", true);
            yield return null;                 // replay has just started
            Assert.IsTrue(Player.Busy);
            Call("SetRecall", false);
            Assert.IsFalse(Player.Busy, "leaving recall left the player busy");
            yield return SpinAndWait();
        }

        [UnityTest]
        public IEnumerator BackAfterTamper()
        {
            Call("SetRecall", true);
            yield return Frames(5);
            Call("ToggleTamper");
            Assert.AreNotEqual(-1, Ledger.VerifyAll(), "tamper demo should break the chain while active");
            Call("SetRecall", false);
            Assert.AreEqual(-1, Ledger.VerifyAll(), "tamper leaked into live play");
            yield return SpinAndWait();
            Assert.AreEqual(-1, Ledger.VerifyAll());
        }

        [UnityTest]
        public IEnumerator OpenCloseRecallRepeatedly()
        {
            for (int i = 0; i < 4; i++)
            {
                Call("SetRecall", true);
                yield return Frames(3 + i * 4);
                Call("SetRecall", false);
                yield return null;
            }
            yield return SpinAndWait();
            yield return SpinAndWait();
        }
    }
}
