using System.Linq;
using Telementor.Overlay;
using Xunit;

namespace Telementor.Tests
{
    public sealed class RightClickTests
    {
        /// <summary>Each letter is one look at the mouse: capital when it's over the overlay, D/d while the button is down.</summary>
        [Theory]
        [InlineData("UUDDUU", 1)]
        [InlineData("UDUDU", 2)]
        [InlineData("uuddUU", 0)] // pressed elsewhere
        [InlineData("UDDuU", 0)]  // released elsewhere
        [InlineData("UDdDU", 0)]  // dragged out and back
        [InlineData("DDU", 0)]    // held from before
        [InlineData("UUuU", 0)]   // only moved over it
        public void Counts_only_full_clicks_on_the_overlay(string looks, int clicks)
        {
            var click = new RightClick();
            Assert.Equal(clicks, looks.Count(c => click.Update(char.ToUpperInvariant(c) == 'D', char.IsUpper(c))));
        }
    }
}
