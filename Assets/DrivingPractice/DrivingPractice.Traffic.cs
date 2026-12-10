using System.Collections.Generic;
using UnityEngine;

namespace BCRoot
{
    // Oncoming background traffic, for realism only: cars drive past in the oncoming lane; no rules, no beaver lines.
    // Only where nothing can clash with a lesson: throughout the school zone and 80 km/h scenarios (no one crosses
    // the road there), and on the plain street past a scenario's end when no other scenario follows. Never inside the
    // other scenarios (stop sign, flashing red, hidden crossing, playground, ambulance, school bus).
    // Cars are Kenney Car Kit models (CC0, Resources/Traffic), picked at random with ordinary cars far more common
    // than vans and trucks. Gaps are random (mostly spread out, sometimes two or three close together), and each
    // car keeps its own speed. The road ahead starts with a few cars already on it. Cars appear far ahead in the haze
    // and are removed behind the player; they move in game time, so they freeze with the drive during a card or after
    // a fail; a new round clears them. In a session the next scene takes them over.
    public sealed partial class DrivingPractice
    {
        const float TrafficSpawnAhead = 210f, TrafficMinAhead = 150f, TrafficBehind = 40f;
        // Kenney cars are toy-proportioned (a sedan is 1.5 x 1.3 x 2.55): stretched to about 1.9 x 1.5 x 4.5 m.
        static readonly Vector3 TrafficScale = new(1.25f, 1.15f, 1.75f);
        static readonly (string model, float weight)[] TrafficMix =
        {
            ("sedan", 5f), ("suv", 4f), ("hatchback-sports", 3f), ("sedan-sports", 1.5f), ("suv-luxury", 1.5f),
            ("taxi", 1f), ("van", 1.2f), ("delivery", .5f), ("truck", .4f)
        };

        readonly List<GameObject> trafficModels = new();
        readonly List<float> trafficWeights = new();
        readonly List<(Transform car, float speedFactor)> trafficCars = new();
        float trafficGap;
        bool trafficSeeded;
        PortSpec.ZoneSpec trafficZone; // the school zone, where oncoming cars slow down too
        Material trafficMaterial;
        const float TrafficFollowGap = 9f;

        void CreateTraffic()
        {
            foreach (var (model, weight) in TrafficMix)
            {
                var prefab = Resources.Load<GameObject>("Traffic/" + model);
                if (!prefab) continue;
                trafficModels.Add(prefab);
                trafficWeights.Add(weight);
            }
            trafficGap = NextTrafficGap();
            if (authoredScenario.Kind == Scenario.SchoolZone) trafficZone = SchoolSpec.zone;
            trafficMaterial = Resources.Load<Material>("Traffic/Stylized_Cars"); // soft lighting, as the parked cars
        }

        void ClearTraffic()
        {
            foreach (var (car, _) in trafficCars) if (car) Destroy(car.gameObject);
            trafficCars.Clear();
            trafficSeeded = false;
        }

        // Mostly 50-150 m apart, now and then a short gap so two or three cars come close together.
        static float NextTrafficGap() => Random.value < .2f ? Random.Range(14f, 28f) : Random.Range(50f, 150f);

        // The farthest scenario-local distance an oncoming car may start at, given the player's distance.
        // Its whole path from there back to the player must avoid this scenario's lesson stretch.
        float TrafficLimit(Scenario kind, float playerDistance)
        {
            var followed = ScenarioLauncher.HasFollowingScenario(gameObject.scene.path);
            if (kind is Scenario.SchoolZone or Scenario.Expressway) return followed ? Length : float.PositiveInfinity;
            if (playerDistance > Length && !followed) return float.PositiveInfinity; // the run-out, after the scenario
            return float.NegativeInfinity;
        }

        float TrafficSpeed(Scenario kind, float localZ)
        {
            if (kind == Scenario.Expressway) return 75f / 3.6f;
            if (trafficZone != null && localZ > trafficZone.from && localZ < trafficZone.to)
                return trafficZone.limitKmh / 3.6f; // oncoming drivers keep to the school zone limit too
            return 45f / 3.6f;
        }

        void SpawnTrafficCar(float localZ, float speedFactor)
        {
            var total = 0f;
            foreach (var w in trafficWeights) total += w;
            var pick = Random.value * total;
            var index = 0;
            while (index < trafficWeights.Count - 1 && (pick -= trafficWeights[index]) > 0f) index++;
            var car = Instantiate(trafficModels[index], transform).transform;
            car.name = "Oncoming " + trafficModels[index].name;
            car.localScale = TrafficScale;
            if (trafficMaterial) // the car kit has one palette material
                foreach (var r in car.GetComponentsInChildren<Renderer>()) r.sharedMaterial = trafficMaterial;
            // Kenney cars face +z; oncoming cars face -z. A little side-to-side jitter within the lane.
            car.SetPositionAndRotation(new Vector3(-Lane + Random.Range(-.25f, .25f), 0f, worldStart + localZ), Quaternion.Euler(0f, 180f, 0f));
            trafficCars.Add((car, speedFactor));
        }

        void StepTraffic(Scenario kind, float dt)
        {
            if (trafficModels.Count == 0) return;
            var player = vehicle.position.z;
            trafficCars.RemoveAll(c => !c.car);
            trafficCars.Sort((a, b) => a.car.position.z.CompareTo(b.car.position.z)); // nearest (lowest z) first
            for (var i = 0; i < trafficCars.Count; i++)
            {
                var (car, factor) = trafficCars[i];
                var p = car.position;
                p.z -= TrafficSpeed(kind, p.z - worldStart) * factor * dt;
                // A faster car never drives through a slower one ahead of it: it follows at a gap instead.
                if (i > 0) p.z = Mathf.Max(p.z, trafficCars[i - 1].car.position.z + TrafficFollowGap);
                car.position = p;
            }
            for (var i = trafficCars.Count - 1; i >= 0; i--)
            {
                if (trafficCars[i].car.position.z >= player - TrafficBehind) continue;
                Destroy(trafficCars[i].car.gameObject);
                trafficCars.RemoveAt(i);
            }

            var limit = TrafficLimit(kind, distance);
            var spawn = Mathf.Min(distance + TrafficSpawnAhead + Random.Range(-20f, 20f), limit);
            if (!trafficSeeded)
            {
                // The round's first step only: a few cars already on the road ahead, so traffic doesn't all appear far
                // off at once. Never later (cars would pop into view), so it is spent even when no traffic is allowed yet.
                trafficSeeded = true;
                if (spawn >= distance + TrafficMinAhead)
                    for (var z = distance + Random.Range(40f, 90f); z < spawn; z += NextTrafficGap())
                        SpawnTrafficCar(z, Random.Range(.85f, 1.15f));
                return;
            }
            if (spawn < distance + TrafficMinAhead) return;
            var farthest = float.NegativeInfinity;
            foreach (var (car, _) in trafficCars) farthest = Mathf.Max(farthest, car.position.z - worldStart);
            if (farthest > spawn - trafficGap) return;
            SpawnTrafficCar(spawn, Random.Range(.85f, 1.15f));
            trafficGap = NextTrafficGap();
        }

        // Session hand-over: the cars keep driving under the new scene.
        void TakeTraffic(DrivingPractice previous)
        {
            foreach (var (car, _) in previous.trafficCars)
                if (car) car.SetParent(transform, true); // so they don't vanish when the previous scene unloads
            trafficCars.AddRange(previous.trafficCars);
            previous.trafficCars.Clear();
            trafficSeeded = true; // the road is already populated from the previous scenario
        }
    }
}
