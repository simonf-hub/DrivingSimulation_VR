using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BCRoot
{
    // The beaver's lines, ported from the prototype's say()/fail() (engine_mid.js, engine_tail.js).
    // Lines: Resources/Data/beaver_lines.json. Voice: Resources/Voice/<id>.wav. Timings: scenario_spec.json.
    internal sealed class BeaverCoach
    {
        internal sealed class Line
        {
            public string Id, Kind, Caption, Text, Side;
        }

        [Serializable] sealed class LineFile { public LineRow[] lines; }
        [Serializable] sealed class LineRow { public string id, kind, caption, text; }

        static Dictionary<string, LineRow> rows;

        // Coaching style (client tests). The "Coach" pill cycles them (remembered); a link to the game's own page can
        // pick one with ?coach=pause, ?coach=live or ?coach=voice.
        // - Pause (default, as the prototype): the drive freezes with a card at each teaching moment.
        // - Live: no pauses; the beaver says it, shown in a speech bubble from the beaver (DrivingPractice.Bubble.cs).
        // - Voice: no pauses and no text while driving (the CC button can still turn the bubble on); everything the
        //   beaver said is listed on the result card afterwards (Heard).
        internal enum Style { Pause, Live, Voice }

        const string StylePref = "BCRoot.CoachStyle";
        static Style? style;

        internal static Style CoachStyle
        {
            get => style ??= ReadStyleSetting();
            set
            {
                style = value;
                PlayerPrefs.SetInt(StylePref, (int)value);
                PlayerPrefs.Save();
            }
        }

        // Live and Voice both keep driving at teaching moments.
        internal static bool Live => CoachStyle != Style.Pause;

        static Style ReadStyleSetting()
        {
            var url = Application.absoluteURL ?? "";
            var query = url.IndexOf('?') is var q and >= 0 ? url.Substring(q + 1).ToLowerInvariant() : "";
            if (query.Contains("coach=voice")) return Style.Voice;
            if (query.Contains("coach=live")) return Style.Live;
            if (query.Contains("coach=pause")) return Style.Pause;
            var saved = PlayerPrefs.GetInt(StylePref, 0);
            return saved is >= 0 and <= 2 ? (Style)saved : Style.Pause;
        }

        // Words on screen while driving: always in Pause and Live; in Voice only with CC on.
        internal bool ShowsTextWhileDriving => CoachStyle != Style.Voice || Subtitles;

        // Every teaching line said since the last result card, in order, once each (not the fail line, which is the
        // card's title, nor start/info lines): the Voice style's recap.
        internal readonly List<Line> Heard = new();

        void Remember(Line line)
        {
            if (line.Kind is "fail" or "info") return;
            foreach (var heard in Heard)
                if (heard.Id == line.Id && heard.Caption == line.Caption) return;
            Heard.Add(line);
        }

        // Practice coaches and pauses; the final test says only fail and info lines.
        internal bool Coaching = true;
        internal bool Subtitles;
        internal bool TiltActive;
        internal string LastFailCode { get; private set; }
        internal float LastSayTime { get; private set; } = float.NegativeInfinity;
        internal bool Paused => card != null;
        // What to draw (DrivingPractice.Cards.cs): the pause-and-explain card, else the short caption near the road.
        internal Line Card => card;
        internal Line Caption => caption;
        // The "cleared" tag (DrivingPractice.Cards.cs): set by a scenario's _done line; DoneAlpha fades it out.
        const float DoneSeconds = 2.5f;
        internal Line Done { get; private set; }
        internal float DoneAlpha => Done == null ? 0f : Mathf.Clamp01(doneTimer / .5f);
        float doneTimer;

        // Counts voiced lines as they start (not chimes), so the beaver can nod once per line, even back to back.
        internal int LinesStarted { get; private set; }
        // The kind of the line last started ("fail" shakes the beaver's head instead of nodding).
        internal string LastLineKind { get; private set; }

        readonly Queue<Line> cardQueue = new();
        // Live/Voice: teaching lines wait for the one being said. A list, so a line pushed out of the "about to speak"
        // slot by an alert goes back to the front instead of being lost.
        readonly List<Line> liveQueue = new();
        float liveHold; // a waiting line is not shown sooner than this after the last one (lines without a voice clip)

        Line card, caption, pendingVoice, pendingAlert;
        float captionTimer, voiceTimer, alertTimer;
        bool chimeIfSilent, chimeWaiting;
        AudioSource voice, previousVoice;
        AudioClip chime;

        static PortSpec.EngineSpec Engine => PortSpec.Current.engine;
        static PortSpec.PauseSpec Pause => PortSpec.Current.modes.practice.pauseAndExplain;

        // Voice plays on the current scene's source; chained scenes re-attach theirs. A line still playing on the
        // previous scene's source is let finish: new lines wait for it, so two lines never overlap at a hand-over.
        internal void Attach(AudioSource source, AudioClip chimeClip)
        {
            if (voice && voice != source && voice.isPlaying) previousVoice = voice;
            voice = source;
            chime = chimeClip;
        }

        internal void Say(string id, string side = null, int? metres = null)
        {
            var line = Resolve(id, side, metres);
            if (line == null) return;
            if (line.Caption == "Look left, right, left" && !TiltActive) line.Caption = "Swipe: left, right, left";
            if (!Coaching && line.Kind != "fail" && line.Kind != "info" && id != "final_cleared") return;
            LastSayTime = Time.unscaledTime;
            Remember(line);

            // End of a scenario (stop_done, amb_done...): said, but shown only as a short "cleared" tag. Its caption
            // ("Pull right and stop") read like an instruction for the next scenario, which starts right after.
            if (id.EndsWith("_done") || id.EndsWith("_done_slow"))
            {
                Done = line;
                doneTimer = Subtitles ? DoneSeconds * 2f : DoneSeconds; // with CC on, time to read the line too
                SpeakSoon(line, true);
                return;
            }

            if (Coaching && Array.IndexOf(Pause.pauseKinds, line.Kind) >= 0 && Array.IndexOf(Pause.noPauseLines, id) < 0)
            {
                if (Live)
                {
                    // No pause. An alert is said at once (the hazard is happening); other teaching lines take turns.
                    if (line.Kind == "alert")
                    {
                        ShowCaption(line);
                        SpeakSoon(line, true);
                    }
                    else liveQueue.Add(line);
                    return;
                }
                // An alert pauses a moment later, so the hazard is in view. (No chime first: the spec chimes only for
                // lines with no recording, and a beep as someone steps out sounded odd.)
                if (line.Kind == "alert" && card == null)
                {
                    pendingAlert = line;
                    alertTimer = Pause.alertDelaySeconds;
                    return;
                }
                cardQueue.Enqueue(line);
                if (card == null) ShowNextCard();
                return;
            }

            ShowCaption(line);
            SpeakSoon(line, true);
        }

        // Ends the drive's coaching and says the fail line. Returns it for the try-again screen.
        internal Line Fail(string code, string id, string side = null, int? metres = null)
        {
            ClearCards();
            pendingVoice = null; // the drive is over: nothing still waiting is said after the fail line
            LastFailCode = code;
            var line = Resolve(id, side, metres) ?? new Line { Id = id, Kind = "fail", Caption = code, Text = code };
            line.Kind = "fail";
            LastSayTime = Time.unscaledTime;
            ShowCaption(line);
            SpeakSoon(line, true);
            return line;
        }

        // The coaching menu is open (the drive waits): the beaver stops mid-line and picks up when it closes. Tick is
        // not called meanwhile, so captions and waiting lines hold too.
        internal void Hold(bool hold)
        {
            if (!voice) return;
            if (hold) voice.Pause();
            else voice.UnPause();
        }

        // Scenario hand-over: forget teaching lines that were waiting their turn (the line being said finishes).
        internal void DropQueued()
        {
            ClearCards();
            if (caption != null && !(voice && voice.isPlaying) && !(previousVoice && previousVoice.isPlaying)) caption = null;
        }

        internal void Dismiss()
        {
            if (card == null) return;
            var closed = card;
            card = null;
            if (cardQueue.Count > 0) ShowNextCard();
            else ShowCaption(closed); // the short version stays near the road as a reminder
        }

        internal void Reset()
        {
            ClearCards();
            caption = pendingVoice = null;
            Done = null;
            Heard.Clear(); // a new round (start or retry): the recap starts over
            LastFailCode = null;
            if (voice) voice.Stop();
            if (previousVoice) previousVoice.Stop();
            previousVoice = null;
            chimeWaiting = false;
        }

        // Real time: voice delay and caption timers run even while a card freezes the drive.
        internal void Tick(float dt)
        {
            if (previousVoice && !previousVoice.isPlaying) previousVoice = null;
            if (chimeWaiting && !previousVoice)
            {
                chimeWaiting = false;
                PlayChime();
            }
            liveHold -= dt;
            if (liveQueue.Count > 0 && pendingVoice == null && liveHold <= 0f && !previousVoice && !(voice && voice.isPlaying))
            {
                var next = liveQueue[0];
                liveQueue.RemoveAt(0);
                ShowCaption(next);
                SpeakSoon(next, true);
                liveHold = 2.5f;
            }
            if (pendingVoice != null && (voiceTimer -= dt) <= 0f && !previousVoice)
            {
                var line = pendingVoice;
                pendingVoice = null;
                if (!PlayVoice(line) && chimeIfSilent) PlayChime();
            }
            if (caption != null && (captionTimer -= dt) <= 0f) caption = null;
            if (Done != null && (doneTimer -= dt) <= 0f) Done = null;
        }

        // Game time: called from the driving substeps, so it stops while paused.
        internal void TickGame(float dt)
        {
            if (pendingAlert == null || card != null || (alertTimer -= dt) > 0f) return;
            var alert = pendingAlert;
            pendingAlert = null;
            if (Live) // switched to Live while it waited: say it, no pause card
            {
                ShowCaption(alert);
                SpeakSoon(alert, true);
                return;
            }
            cardQueue.Enqueue(alert);
            ShowNextCard();
        }

        // Player-facing names and one-line descriptions (the coaching menu, DrivingPractice.Cards.cs).
        internal static string StyleName(Style s) => s switch
        {
            Style.Pause => "Step by step",
            Style.Live => "Talk me through it",
            _ => "Voice only"
        };

        internal static string StyleBlurb(Style s) => s switch
        {
            Style.Pause => "The drive pauses at key moments so the beaver can explain.",
            Style.Live => "The beaver coaches as you drive, in speech bubbles. No pauses.",
            _ => "Just the beaver's voice while you drive. A summary at the end."
        };

        // Switches style mid-drive, carrying over what is on screen or waiting.
        internal void SetStyle(Style next)
        {
            if (next == CoachStyle) return;
            CoachStyle = next;
            if (Live) // away from Pause mid-card: carry on driving; waiting cards are said instead
            {
                // The card on screen becomes the caption at once; its voice (playing or about to) carries on.
                var showing = card;
                card = null;
                while (cardQueue.Count > 0) liveQueue.Add(cardQueue.Dequeue());
                if (showing != null)
                {
                    ShowCaption(showing);
                    if (voice && voice.isPlaying && voice.clip) captionTimer = Mathf.Max(captionTimer, voice.clip.length - voice.time + .8f);
                }
            }
            else // to Pause: waiting lines become cards
            {
                foreach (var waiting in liveQueue) cardQueue.Enqueue(waiting);
                liveQueue.Clear();
                if (card == null && cardQueue.Count > 0) ShowNextCard();
            }
        }

        // CC toggles on its button or the C key (the Coach button is handled by the coaching menu). Returns true when
        // the player tapped to close a card. Areas are in screen pixels (origin bottom left).
        internal bool ReadDismissInput(MobileDrivingControls controls, Rect ccArea, Rect modeArea)
        {
            if (controls.PressedThisFrame(out var p))
            {
                if (ccArea.Contains(p))
                {
                    Subtitles = !Subtitles;
                    return false;
                }
                if (modeArea.Contains(p)) return false;
                return Paused;
            }
            var keyboard = Keyboard.current;
            if (keyboard == null) return false;
            if (keyboard.cKey.wasPressedThisFrame) Subtitles = !Subtitles;
            return Paused && (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame ||
                keyboard.numpadEnterKey.wasPressedThisFrame);
        }

        // Plain text for the headset, where the screen overlay is not drawn.
        internal string HeadsetText
        {
            get
            {
                if (card != null) return $"{card.Caption}\n{card.Text}\n(press a button to continue)";
                if (!ShowsTextWhileDriving) return "";
                if (caption == null) return Done != null ? "Scenario cleared" : "";
                return Subtitles && caption.Text != caption.Caption ? $"{caption.Caption}\n{caption.Text}" : caption.Caption;
            }
        }

        void ShowNextCard()
        {
            card = cardQueue.Dequeue();
            caption = null; // only the card on screen
            SpeakSoon(card, true);
        }

        void ShowCaption(Line line)
        {
            caption = line;
            captionTimer = line.Kind == "fail" ? Engine.failCaptionSeconds : Engine.captionSeconds;
        }

        void SpeakSoon(Line line, bool chimeWhenSilent)
        {
            // A line still waiting for its voice is not dropped: it goes back to the front of the queue.
            if (pendingVoice != null && pendingVoice != line) liveQueue.Insert(0, pendingVoice);
            pendingVoice = line;
            voiceTimer = Engine.voiceDelaySeconds; // the text appears first; the voice follows
            chimeIfSilent = chimeWhenSilent;
        }

        bool PlayVoice(Line line)
        {
            if (!voice) return false;
            // {side} lines try <id>_left / <id>_right first.
            var clip = line.Side != null ? Resources.Load<AudioClip>($"Voice/{line.Id}_{line.Side}") : null;
            if (!clip) clip = Resources.Load<AudioClip>($"Voice/{line.Id}");
            if (!clip) return false;
            voice.Stop();
            voice.clip = clip;
            voice.Play();
            LastLineKind = line.Kind;
            LinesStarted++;
            // Live: the bubble stays while the beaver is talking, and a moment after.
            if (Live && caption == line) captionTimer = Mathf.Max(captionTimer, clip.length + .8f);
            return true;
        }

        void PlayChime()
        {
            if (previousVoice && previousVoice.isPlaying) chimeWaiting = true; // after the previous scene's line ends
            else if (voice && chime) voice.PlayOneShot(chime, .35f);
        }

        void ClearCards()
        {
            card = pendingAlert = null;
            cardQueue.Clear();
            liveQueue.Clear();
        }

        internal static Line Resolve(string id, string side, int? metres)
        {
            if (rows == null) Load();
            if (!rows.TryGetValue(id, out var row))
            {
                Debug.LogError($"Unknown beaver line '{id}'.");
                return null;
            }
            string Fill(string s) => s.Replace("{side}", side ?? "{side}").Replace("{m}", metres?.ToString() ?? "{m}");
            return new Line { Id = id, Kind = row.kind, Caption = Fill(row.caption), Text = Fill(row.text), Side = side };
        }

        static void Load()
        {
            var asset = Resources.Load<TextAsset>("Data/beaver_lines");
            if (!asset) throw new InvalidOperationException("Missing Resources/Data/beaver_lines.json");
            rows = new Dictionary<string, LineRow>();
            foreach (var row in JsonUtility.FromJson<LineFile>(asset.text).lines) rows[row.id] = row;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache()
        {
            rows = null; // re-read edits on each Play, even with domain reload off
            style = null;
        }
    }
}
