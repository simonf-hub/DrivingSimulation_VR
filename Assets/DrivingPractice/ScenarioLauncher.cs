using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BCRoot
{
    public sealed class ScenarioLauncher : MonoBehaviour
    {
        [SerializeField] string[] scenarios;

        static readonly List<string> session = new();
        static readonly List<string> allScenes = new(); // every valid scenario, for a new driving test
        static string launcherScene;
        static DrivingPractice stagedScenario;
        static Scene previousScene;
        static float nextStart; // world z where the next scenario begins: the current one's end plus the gap
        // "How to drive" (DrivingPractice.Tutorial.cs): opened from the picker's button, not one of the scenarios.
        const string TutorialScene = "Assets/Scenes/Tutorial.unity";

        // Calm road between chained scenarios: about 5 s at 50 km/h in practice, so one scenario's last words don't run
        // into the next; the driving test's own (scenario_spec.json modes.finalTest.calmRoadMetres, about 8 s).
        const float PracticeGapMetres = 70f;
        static float GapMetres => IsTest ? PortSpec.Current.modes.finalTest.calmRoadMetres : PracticeGapMetres;

        internal static int CompletedCount { get; private set; }
        internal static int ScenarioCount => session.Count;
        internal static bool HasRemaining => CompletedCount < ScenarioCount;
        // The driving test: no coaching, a failed scenario is retried on its own, one time limit for the whole test.
        internal static bool IsTest { get; private set; }
        internal static float TestSecondsLeft { get; set; }
        // The driving test's record, one list per scenario in session order: the beaver mistake lines (ids) said there.
        // A scenario before CompletedCount was passed; its tries are its mistakes plus one. Read by the results summary.
        static readonly List<List<string>> testMistakes = new();
        internal static IReadOnlyList<string> SessionScenes => session;
        internal static IReadOnlyList<string> MistakesIn(int index) => index < testMistakes.Count ? testMistakes[index] : new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession()
        {
            SceneManager.sceneLoaded -= StageLoadedScenario;
            stagedScenario = null;
            previousScene = default;
            nextStart = 0f;
            session.Clear();
            testMistakes.Clear();
            allScenes.Clear();
            CompletedCount = 0;
            IsTest = false;
            launcherScene = null;
        }

        // Lists the valid scenario scenes, then shows the scenario picker (ScenarioPicker.cs): one scenario, or the
        // driving test. In a headset (no screen menu) all of them start at once, in a random order, as before.
        void Start()
        {
            ResetSession();
            if (scenarios == null || scenarios.Length == 0)
            {
                Debug.LogError("Assign at least one scenario scene path.", this);
                return;
            }

            var valid = new List<string>();
            foreach (var scene in scenarios)
            {
                if (valid.Contains(scene)) continue;
                if (SceneUtility.GetBuildIndexByScenePath(scene) < 0 || scene == gameObject.scene.path)
                {
                    Debug.LogError($"Assign an enabled scenario scene. Invalid path: '{scene}'.", this);
                    return;
                }
                valid.Add(scene);
            }

            launcherScene = gameObject.scene.path;
            allScenes.AddRange(valid);
            if (UnityEngine.XR.XRSettings.isDeviceActive)
            {
                Play(Shuffled(valid));
                return;
            }
            var tutorial = SceneUtility.GetBuildIndexByScenePath(TutorialScene) >= 0 ? () => Play(new[] { TutorialScene }) : (System.Action)null;
            if (tutorial == null) Debug.LogWarning($"Add {TutorialScene} to Build Settings for the picker's How to drive button.", this);
            gameObject.AddComponent<ScenarioPicker>().Show(valid, scenes => Play(scenes), PlayTest, tutorial);
        }

        // Starts a session of these scenes, in this order (one scene: a single practice scenario).
        static void Play(IReadOnlyList<string> scenes, bool test = false)
        {
            SceneManager.sceneLoaded -= StageLoadedScenario; // a next scene still loading for the old session isn't staged into this one
            session.Clear();
            session.AddRange(scenes);
            testMistakes.Clear();
            foreach (var _ in scenes) testMistakes.Add(new List<string>());
            IsTest = test;
            TestSecondsLeft = test ? PortSpec.Current.modes.finalTest.timeLimitSeconds : 0f;
            CompletedCount = 0;
            stagedScenario = null;
            previousScene = default;
            nextStart = 0f;
            SceneManager.LoadSceneAsync(session[0], LoadSceneMode.Single);
        }

        // The driving test: scenarioCount different scenarios, picked at random.
        static void PlayTest()
        {
            var order = Shuffled(allScenes);
            var count = Mathf.Clamp(PortSpec.Current.modes.finalTest.scenarioCount, 1, order.Count);
            Play(order.GetRange(0, count), true);
        }

        static List<string> Shuffled(List<string> scenes)
        {
            var order = new List<string>(scenes);
            for (var i = order.Count - 1; i > 0; i--)
            {
                var j = Random.Range(0, i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            return order;
        }

        // From the scenario picker (launcher scene known), as opposed to a scenario scene opened on its own.
        internal static bool HasPicker => launcherScene != null;

        internal static void ShowPicker()
        {
            if (launcherScene != null) SceneManager.LoadSceneAsync(launcherScene, LoadSceneMode.Single);
        }

        // One scenario on its own, as a practice drive (the results summary's Practise button).
        internal static void PlayScenario(string scene) => Play(new[] { scene });

        // A mistake in the scenario being driven (the beaver's mistake line), for the driving test's results summary.
        internal static void RecordMistake(string scenePath, string lineId)
        {
            if (IsTest && IsCurrentScenario(scenePath)) testMistakes[CompletedCount].Add(lineId);
        }

        // The picked scenario again, or a new driving test (newly picked scenarios).
        internal static void Replay()
        {
            if (IsTest && allScenes.Count > 0) PlayTest();
            else if (session.Count > 0) Play(new List<string>(session));
        }

        internal static bool IsCurrentScenario(string path) =>
            HasRemaining && session[CompletedCount] == path;

        internal static bool HasFollowingScenario(string path) =>
            IsCurrentScenario(path) && CompletedCount + 1 < ScenarioCount;

        internal static void PreloadFollowing(DrivingPractice current)
        {
            if (!HasFollowingScenario(current.gameObject.scene.path)) return;
            nextStart = current.WorldEnd + GapMetres;
            SceneManager.sceneLoaded += StageLoadedScenario;
            SceneManager.LoadSceneAsync(session[CompletedCount + 1], LoadSceneMode.Additive);
        }

        static void StageLoadedScenario(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Additive || CompletedCount + 1 >= ScenarioCount ||
                scene.path != session[CompletedCount + 1]) return;

            SceneManager.sceneLoaded -= StageLoadedScenario;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent<DrivingPractice>(out var next)) continue;
                next.StageForSession(nextStart, GapMetres);
                stagedScenario = next;
                return;
            }

            Debug.LogError($"No Driving Practice controller found in {scene.path}.");
        }

        internal static bool TryAdvance(DrivingPractice current)
        {
            if (!stagedScenario || !HasFollowingScenario(current.gameObject.scene.path)) return false;

            var next = stagedScenario;
            stagedScenario = null;
            CompletedCount++;
            current.LeaveSessionSection();
            SceneManager.SetActiveScene(next.gameObject.scene);
            next.EnterSessionSection(current);
            if (previousScene.IsValid()) SceneManager.UnloadSceneAsync(previousScene);
            previousScene = current.gameObject.scene;
            PreloadFollowing(next);
            return true;
        }

        internal static bool TryCompleteFinalScenario(string path)
        {
            if (!IsCurrentScenario(path) || CompletedCount + 1 != ScenarioCount) return false;
            CompletedCount++;
            return true;
        }

    }
}
