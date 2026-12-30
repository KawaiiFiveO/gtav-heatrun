using System;
using System.Collections.Generic;

namespace RivalCars.Heat
{
    enum MessageKind { Info, Points, Heat, Money, Police, Bad }

    /// <summary>One message: text, and a value on its right, such as points, with a smaller one after it; empty for none.</summary>
    sealed class Message
    {
        public string Text, Value, Extra;
        public MessageKind Kind;
        public int At;
        /// <summary>Time shown, ms.</summary>
        public int Lasts;
    }

    /// <summary>Messages of a run, in place of the game's notifications: the latest few, each for a short time. No game calls.</summary>
    sealed class MessageBar
    {
        public const int MostRows = 3;
        /// <summary>Time shown, ms.</summary>
        public const int ShownMs = 4000;
        /// <summary>Time shown for one with a changing value, from its last change, and of fading in and out, ms.</summary>
        const int HeldMs = 2400, FadeMs = 200;

        readonly List<Message> messages = new List<Message>();

        public void Add(int now, string text, string value, MessageKind kind, string extra = "")
        {
            messages.Add(new Message { Text = text, Value = value, Extra = extra, Kind = kind, At = now, Lasts = ShownMs });
            if (messages.Count > MostRows)
            {
                messages.RemoveAt(0);
            }
        }

        /// <summary>Keeps a message whose value changes: held is the one from the last call, null for a new one. Returns the one shown.</summary>
        public Message Hold(int now, Message held, string text, string value, MessageKind kind, int lasts = HeldMs)
        {
            // Others push it out.
            if (held == null || !messages.Contains(held))
            {
                Add(now, text, value, kind);
                held = messages[messages.Count - 1];
                held.Lasts = lasts;
                return held;
            }
            held.Text = text;
            held.Value = value;
            held.At = Math.Max(held.At, now - FadeMs);
            return held;
        }

        /// <summary>Those to show now, oldest first, each from 0 for faded out to 1.</summary>
        public IEnumerable<(Message Message, float Shown)> Rows(int now)
        {
            // The game's time starts over when a save is loaded.
            messages.RemoveAll(m => now - m.At >= m.Lasts || now < m.At);
            foreach (Message message in messages)
            {
                int age = now - message.At;
                yield return (message, Math.Min(1f, Math.Min((age + 1f) / FadeMs, (message.Lasts - age) / (float)FadeMs)));
            }
        }
    }
}
