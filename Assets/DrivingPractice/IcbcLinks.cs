using System;
using UnityEngine;

namespace BCRoot
{
    // Official ICBC references for the driving test results summary (DrivingPractice.Results.cs), loaded from
    // Resources/Data/icbc_links.json: one topic per rule (page title, chapter, pages, link) and, for every beaver
    // mistake line, the topic that explains it.
    [Serializable]
    internal sealed class IcbcLinks
    {
        public string guide, checkedOn;
        public Topic[] topics;
        public LineTopic[] lines;
        public SceneTopic[] scenarios;

        [Serializable] internal sealed class Topic { public string id, title, chapter, pages, url; }
        [Serializable] internal sealed class LineTopic { public string line, topic, label; }
        [Serializable] internal sealed class SceneTopic { public string scene, topic; }

        static IcbcLinks current;
        internal static IcbcLinks Current => current ??= Load();

        static IcbcLinks Load()
        {
            const string path = "Data/icbc_links";
            var asset = Resources.Load<TextAsset>(path);
            if (!asset) throw new InvalidOperationException($"Missing Resources/{path}.json");
            var links = JsonUtility.FromJson<IcbcLinks>(asset.text);
            if (links?.topics == null || links.lines == null) throw new InvalidOperationException($"Resources/{path}.json has no topics or lines.");
            return links;
        }

        // The topic for a beaver mistake line, or null for lines with no ICBC reference (time_up).
        internal Topic TopicFor(string lineId) => Find(Entry(lineId)?.topic);

        // A scenario's own topic, from its scene path (scene file name), or null if it has none.
        internal Topic TopicForScene(string scenePath)
        {
            var scene = System.IO.Path.GetFileNameWithoutExtension(scenePath);
            if (scenarios != null)
                foreach (var s in scenarios)
                    if (s.scene == scene) return Find(s.topic);
            return null;
        }

        Topic Find(string id)
        {
            if (id == null) return null;
            foreach (var t in topics)
                if (t.id == id) return t;
            return null;
        }

        // How a mistake is named in the summary: the agreed label if the file gives one, else the line's caption.
        internal string Label(string lineId, string caption) => Entry(lineId) is { label: { Length: > 0 } label } ? label : caption;

        LineTopic Entry(string lineId)
        {
            foreach (var l in lines)
                if (l.line == lineId) return l;
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => current = null;
    }
}
