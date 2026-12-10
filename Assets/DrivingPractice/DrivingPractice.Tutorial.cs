using UnityEngine;

namespace BCRoot
{
    // "How to drive" (Tutorial scene, opened from the picker): the prototype's warm-up, controls only. On a plain street
    // the beaver walks through Slower to 30, Slower to stop, Faster to 30, Faster to 50 (tut_1 to tut_5). Nothing fails:
    // braking again too soon says tut_too_fast instead of a rear-end, going to 80 says tut_limit instead of speeding.
    // A step not done after 9 s is asked again. Ends on the "Warm-up done" card (DrivingPractice.Cards.cs).
    public sealed partial class DrivingPractice
    {
        const float TutorialRepeatSeconds = 9f, TutorialEndDelay = 1.5f;
        static readonly string[] TutorialLines = { "tut_1", "tut_2", "tut_3", "tut_4", "tut_5" };

        int tutorialStep;
        float tutorialStepTime, tutorialRepeat, tutorialEndIn;
        bool tutorialLimitSaid;

        bool IsTutorial => authoredScenario.Kind == Scenario.Tutorial;

        void StartTutorial()
        {
            tutorialStep = 0;
            tutorialStepTime = tutorialRepeat = tutorialEndIn = 0f;
            tutorialLimitSaid = false;
            coach.Say(TutorialLines[0]);
        }

        void StepTutorial(float dt)
        {
            if (tutorialStep >= TutorialLines.Length)
            {
                // "You're ready!" said: a moment to hear it, then the done card.
                if ((tutorialEndIn -= dt) > 0f) return;
                finished = true;
                End("Warm-up done");
                return;
            }

            tutorialStepTime += dt;
            tutorialRepeat += dt;
            if (TutorialStepDone())
            {
                tutorialStep++;
                tutorialStepTime = tutorialRepeat = 0f;
                if (tutorialStep < TutorialLines.Length) coach.Say(TutorialLines[tutorialStep]);
                else tutorialEndIn = TutorialEndDelay;
            }
            else if (tutorialRepeat > TutorialRepeatSeconds)
            {
                tutorialRepeat = 0f;
                coach.Say(TutorialLines[tutorialStep]);
            }

            // Past the end of the street before finishing (left idling at 50): start over from the top.
            if (distance >= Length && result == null) StartRound();
        }

        // Prototype TUT_STEPS: the step whose line was said last is done.
        bool TutorialStepDone()
        {
            var target = Speeds[gear];
            switch (tutorialStep)
            {
                case 0: return target == 30 && speed <= 30.5f;
                case 1: return speed <= .01f;
                case 2: return target >= 30 && speed >= 29.5f;
                case 3: return speed >= 49.5f;
                default:
                    if (target > 50)
                    {
                        if (!tutorialLimitSaid) coach.Say("tut_limit");
                        tutorialLimitSaid = true;
                        return false;
                    }
                    return tutorialStepTime > 3f && speed <= 50.5f;
            }
        }
    }
}
