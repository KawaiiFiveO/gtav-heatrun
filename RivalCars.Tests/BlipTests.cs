using System.Collections.Generic;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class BlipTests
    {
        static GameBlip Blip(int handle, float east, bool onEdge = false) => new GameBlip { Handle = handle, Mark = new MapMark { Place = new Vector3(east, 0f, 50f), OnEdge = onEdge } };

        [Theory]
        // Ammu-Nation, barber, Los Santos Customs, and the personal car.
        [InlineData(110, "gun", null)]
        [InlineData(71, "scissors", null)]
        [InlineData(72, "wrench", null)]
        [InlineData(225, "car", null)]
        // Michael, strangers, and the numbers 1, 10, and 11.
        [InlineData(78, "dot", "M")]
        [InlineData(66, "dot", "?")]
        [InlineData(17, "dot", "1")]
        [InlineData(26, "dot", "10")]
        [InlineData(199, "dot", "11")]
        // Any other.
        [InlineData(1, "dot", null)]
        [InlineData(99999, "dot", null)]
        public void BlipsHaveAnIconOrALetter(int sprite, string icon, string letter)
        {
            MapMark mark = BlipLook.MarkOf(sprite);
            Assert.True(BlipLook.Shows(sprite));
            Assert.Equal((MapMarkKind.Blip, icon, letter), (mark.Kind, mark.Icon, mark.Letter));
        }

        [Fact]
        public void PoliceLookAsInARun()
        {
            Assert.Equal(new[] { MapMarkKind.Police, MapMarkKind.Helicopter }, new[] { 42, 43 }.Select(s => BlipLook.MarkOf(s).Kind));
            Assert.True(BlipLook.IsPolice(42) && BlipLook.IsPolice(43));
            // A police station isn't.
            Assert.False(BlipLook.IsPolice(60));
        }

        [Theory]
        // The player, the waypoint, and gas stations.
        [InlineData(6)]
        [InlineData(8)]
        [InlineData(361)]
        public void SomeBlipsAreLeftOut(int sprite) => Assert.False(BlipLook.Shows(sprite));

        [Fact]
        public void ShowsWhatTheMinimapDoes() => Assert.Equal(new[] { 2, 4, 5, 6, 8, 9, 10 }, Enumerable.Range(0, 11).Where(BlipLook.OnMinimap));

        [Theory]
        // Police car and helicopter.
        [InlineData(42, false, false, true)]
        [InlineData(43, false, false, true)]
        // Ammu-Nation, Los Santos Customs, a mission of Michael, and a police station.
        [InlineData(110, false, false, false)]
        [InlineData(72, false, false, false)]
        [InlineData(78, false, false, false)]
        [InlineData(60, false, false, false)]
        // The personal car, and a place with a route.
        [InlineData(225, true, false, true)]
        [InlineData(1, false, true, true)]
        public void MinimalLeavesOutPlaces(int sprite, bool onVehicleOrPed, bool hasRoute, bool shows) => Assert.Equal(shows, BlipLook.IsMinimal(sprite, onVehicleOrPed, hasRoute));

        [Fact]
        public void ShowsTheNearestAndThoseThatStayAtTheEdge()
        {
            GameBlip[] blips = { Blip(1, 5000f, true), Blip(2, 400f), Blip(3, 451f), Blip(4, 100f), Blip(5, 9000f, true) };
            List<int> Shown(int most) => GameBlips.Nearest(blips, Vector3.Zero, 450f, most).Select(b => b.Handle).ToList();
            Assert.Equal(new[] { 4, 2, 1, 5 }, Shown(30));
            Assert.Equal(new[] { 4, 2, 1 }, Shown(3));
        }
    }
}
