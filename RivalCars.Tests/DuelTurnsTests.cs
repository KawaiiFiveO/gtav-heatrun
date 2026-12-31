using System;
using System.Linq;
using Xunit;

namespace RivalCars.Tests
{
    public class DuelTurnsTests
    {
        static string[] Turns(DuelTurns turns, int count) => Enumerable.Range(0, count).Select(_ =>
        {
            string next = turns.Next;
            turns.Use(next);
            return next;
        }).ToArray();

        [Fact]
        public void RivalsComeInOrderAndAgainFromTheFirst() =>
            Assert.Equal(new[] { "Keisuke", "El Gato", "Bunta", "Keisuke", "El Gato", "Bunta", "Keisuke" }, Turns(new DuelTurns { Names = new[] { "Keisuke", "El Gato", "Bunta" } }, 7));

        [Fact]
        public void OneRivalComesEveryTimeAndANameCanBeThereTwice()
        {
            Assert.Equal(new[] { "Bunta", "Bunta", "Bunta" }, Turns(new DuelTurns { Names = new[] { "Bunta" } }, 3));
            Assert.Equal(new[] { "Bunta", "Bunta", "Gina", "Bunta" }, Turns(new DuelTurns { Names = new[] { "Bunta", "Bunta", "Gina" } }, 4));
        }

        [Fact]
        public void TheTurnStaysUntilADuelWithThatRival()
        {
            var turns = new DuelTurns { Names = new[] { "Keisuke", "Bunta" } };
            turns.Use("Bunta");
            turns.Use("");
            Assert.Equal("Keisuke", turns.Next);
            turns.Use("keisuke");
            Assert.True(turns.IsNext("BUNTA") && !turns.IsNext("Keisuke"));
            Assert.True(turns.Has("keisuke") && turns.Has("Bunta") && !turns.Has("Gina"));
        }

        [Fact]
        public void NewNamesStartAtTheFirst()
        {
            var turns = new DuelTurns { Names = new[] { "Keisuke", "Bunta" } };
            turns.Use("Keisuke");
            turns.Names = new[] { "Keisuke", "Bunta" };
            Assert.Equal("Keisuke", turns.Next);
        }

        [Fact]
        public void WithNoNamesNobodyIsNext()
        {
            var turns = new DuelTurns();
            turns.Use("");
            Assert.Equal("", turns.Next);
            Assert.False(turns.Any || turns.IsNext("") || turns.Has(""));
            turns.Names = new[] { "Keisuke" };
            turns.Names = Array.Empty<string>();
            Assert.False(turns.Any || turns.IsNext("Keisuke"));
        }
    }
}
