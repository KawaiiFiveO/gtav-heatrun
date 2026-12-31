using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>
    /// A start animation of a duel, as in the videos in references/1v1-animation/: its shots, the distance between both cars, and
    /// when text and fades show. Times are from its start, s. No game calls.
    /// </summary>
    sealed class IntroCamera
    {
        /// <summary>Between both cars' middles at the start, at the camera's end, and from the race's start on, m.</summary>
        public const float FirstGap = 26f, CloseGap = 11f, LastGap = 20f;

        /// <summary>It looks back along the road, crosses in front of the first car, and goes back along its side, while the other one closes in.</summary>
        public static readonly IntroCamera Short = new IntroCamera(new[]
        {
            new IntroShot(40f, true, 1, new Vector3(1.76f, 4.28f, 1.23f), false, new[]
            {
                new[] { 0f, 6.9f, -0.9f, 1.35f, -4.8f, -3f },
                new[] { 0.5f, 5.2f, 0f, 1.25f, -2.5f, -3f },
                new[] { 0.85f, 4.4f, 0.55f, 1.15f, -0.5f, -3f },
                new[] { 1.15f, 3.9f, 0.95f, 1.02f, 2f, -3f },
                new[] { 1.5f, 3.45f, 1.28f, 0.93f, 4.5f, -3f },
                new[] { 1.8f, 3f, 1.5f, 0.88f, 7.5f, -3f },
                new[] { 2.3f, 2.3f, 1.8f, 0.85f, 11f, -3f },
                new[] { 2.97f, 0.9f, 1.95f, 0.85f, 20f, -3f },
                new[] { 3.5f, 0.1f, 2.02f, 0.85f, 30f, -3f },
            }),
        }, 1.2f, 3.5f)
        {
            TitleUntil = 3.5f,
            CardUntil = 3.5f,
        };

        static readonly Vector3 LongCar = new Vector3(1.78f, 4.675f, 1.36f);

        /// <summary>
        /// Four shots of the rival's car, and one of the car in front with the other behind it. The keys are by
        /// references/hud/intro_fit.py, which works them out from the video's frames.
        /// </summary>
        public static readonly IntroCamera Long = new IntroCamera(new[]
        {
            // Down behind its tail.
            new IntroShot(19.8f, false, 1, LongCar, true, new[]
            {
                new[] { 0f, -6.06f, 0f, 2.6f, 180f, -0.6f },
                new[] { 0.4f, -6.06f, 0f, 2.34f, 180f, -0.6f },
                new[] { 0.8f, -6.06f, 0f, 2.08f, 180f, -0.6f },
                new[] { 1.2f, -6.06f, 0f, 1.82f, 180f, -0.6f },
                new[] { 1.6f, -6.06f, 0f, 1.56f, 180f, -0.6f },
                new[] { 2f, -6.06f, 0f, 1.34f, 180f, -0.6f },
                new[] { 2.3f, -6.06f, 0f, 1.2f, 180f, -0.6f },
                new[] { 2.93f, -6.06f, 0f, 0.99f, 180f, -0.1f },
            }),
            // From its headlights along the side.
            new IntroShot(25.3f, false, -1, LongCar, true, new[]
            {
                new[] { 2.93f, 5.95f, 1.5f, 0.84f, 43.5f, -1.7f },
                new[] { 3.1f, 5.28f, 1.45f, 0.84f, 43f, -1.6f },
                new[] { 3.3f, 4.52f, 1.38f, 0.84f, 41.8f, -1.5f },
                new[] { 3.5f, 3.83f, 1.32f, 0.84f, 40.6f, -1.4f },
                new[] { 3.7f, 3.19f, 1.29f, 0.84f, 38.8f, -1.4f },
                new[] { 3.9f, 2.62f, 1.31f, 0.84f, 36.3f, -1.2f },
                new[] { 4.1f, 2.03f, 1.38f, 0.84f, 35f, -0.7f },
                new[] { 4.3f, 1.27f, 1.5f, 0.84f, 36.2f, -0.3f },
                new[] { 4.5f, 0.38f, 1.68f, 0.86f, 41.4f, -0.2f },
                new[] { 4.7f, -0.6f, 1.95f, 0.87f, 49.8f, -0.4f },
                new[] { 4.85f, -1.3f, 2.17f, 0.87f, 58f, -0.8f },
                new[] { 5f, -2.02f, 2.41f, 0.87f, 67f, -1.1f },
            }),
            // Over its other side, from the hood to the rear.
            new IntroShot(23.9f, false, 1, LongCar, true, new[]
            {
                new[] { 5f, 5.76f, 2.19f, 2.62f, 39.3f, -32f },
                new[] { 5.1f, 5.57f, 2.19f, 2.59f, 39.1f, -31.4f },
                new[] { 5.6f, 4.61f, 2.19f, 2.49f, 38.6f, -29f },
                new[] { 6.1f, 3.64f, 2.19f, 2.48f, 37.5f, -28.4f },
                new[] { 6.6f, 2.6f, 2.19f, 2.47f, 36.7f, -27.6f },
                new[] { 7f, 1.77f, 2.2f, 2.46f, 34.8f, -26.4f },
                new[] { 7.35f, 1.25f, 2.22f, 2.52f, 33f, -26f },
                new[] { 8f, 0.6f, 2.24f, 2.55f, 31f, -26f },
            }),
            // Low in front of it.
            new IntroShot(25.9f, false, -1, LongCar, true, new[]
            {
                new[] { 8f, 6.7f, 0.98f, 0.6f, 18.4f, 6.45f },
                new[] { 12.45f, 6.7f, 0.98f, 0.6f, 18.4f, 6.45f },
            }),
            // Up to the front corner of the car in front.
            new IntroShot(31.7f, true, 1, LongCar, true, new[]
            {
                new[] { 12.45f, 6f, 1.66f, 0.78f, 21f, 2.3f },
                new[] { 12.9f, 5.67f, 1.65f, 0.82f, 22.1f, 1.9f },
                new[] { 13.3f, 5.28f, 1.63f, 0.86f, 23.5f, 1.25f },
                new[] { 13.7f, 4.8f, 1.61f, 0.9f, 25.4f, 0.6f },
                new[] { 14.1f, 4.22f, 1.59f, 0.91f, 28f, 0.25f },
                new[] { 14.4f, 3.71f, 1.57f, 0.9f, 30.6f, 0.3f },
                new[] { 14.7f, 3.22f, 1.56f, 0.89f, 33.8f, 0.5f },
                new[] { 14.9f, 2.93f, 1.56f, 0.88f, 36f, 0.7f },
                new[] { 15.4f, 2.4f, 1.56f, 0.87f, 40.5f, 0.9f },
            }),
        }, 9.9f, 12.3f)
        {
            TitleFrom = 0.4f,
            TitleUntil = 2.93f,
            CardFrom = 8.3f,
            CardUntil = 12.45f,
            CardAtTop = true,
            fades = new[]
            {
                new Fade(Color.Black, -1f, -0.5f, 0f, 0.6f),
                new Fade(Color.White, 7.28f, 7.7f, 8.25f, 8.6f),
                new Fade(Color.Black, 11.95f, 12.4f, 12.5f, 13.55f),
                new Fade(Color.Black, 14.6f, 15.3f, 16f, 17f),
            },
        };

        readonly float closesFrom, closesUntil;
        Fade[] fades = Array.Empty<Fade>();

        IntroCamera(IReadOnlyList<IntroShot> shots, float closesFrom, float closesUntil)
        {
            Shots = shots;
            this.closesFrom = closesFrom;
            this.closesUntil = closesUntil;
        }

        public IReadOnlyList<IntroShot> Shots { get; }

        public float Length => Shots[Shots.Count - 1].Until;

        /// <summary>When the title and the nameplate show.</summary>
        public float TitleFrom { get; private set; }
        public float TitleUntil { get; private set; }
        public float CardFrom { get; private set; }
        public float CardUntil { get; private set; }

        /// <summary>The nameplate is at the top left; otherwise at the lower right.</summary>
        public bool CardAtTop { get; private set; }

        public IntroShot ShotAt(float time) => Shots.FirstOrDefault(s => time < s.Until) ?? Shots[Shots.Count - 1];

        /// <summary>Color over the whole picture, by its alpha; clear for none.</summary>
        public Color ShadeAt(float time)
        {
            Fade fade = fades.OrderByDescending(f => f.At(time)).FirstOrDefault();
            return fade == null ? Color.Transparent : Color.FromArgb((int)Math.Round(255f * fade.At(time)), fade.Color);
        }

        /// <summary>From one car's middle to the other's, m. hold is how long both are held after the camera's end, s.</summary>
        public float GapAt(float time, float hold) =>
            time < Length ? Mix(FirstGap, CloseGap, (time - closesFrom) / (closesUntil - closesFrom)) : Mix(CloseGap, LastGap, (time - Length) / hold);

        static float Mix(float a, float b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return a + (b - a) * t * t * (3f - 2f * t);
        }

        /// <summary>To a color and back.</summary>
        sealed class Fade
        {
            readonly float from, full, until, clear;

            public Fade(Color color, float from, float full, float until, float clear)
            {
                Color = color;
                this.from = from;
                this.full = full;
                this.until = until;
                this.clear = clear;
            }

            public Color Color { get; }

            /// <summary>0 to 1.</summary>
            public float At(float time) => Math.Max(0f, Math.Min(1f, Math.Min((time - from) / (full - from), (clear - time) / (clear - until))));
        }
    }
}
