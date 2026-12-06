namespace xNo.Tests
{
    public class GameTileTests : BaseTestContext
    {
        [Theory]
        [InlineData(null, "")]
        [InlineData(false, "O")]
        [InlineData(true, "X")]
        public void GIVEN_Game_Tile_Owned_WHEN_Displayed_THEN_Render_Correct_Glyph(bool? isCpu, string expected)
        {
            var tile = new Tile { OwnedBy = isCpu is null ? null : new Player { Name = "p", IsCpu = isCpu.Value } };
            var cut = Render<GameTile>(p => p.Add(x => x.Tile, tile));
            cut.Find(".tile-glyph").TextContent.MarkupMatches(expected);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void GIVEN_IsPlayerTurn_WHEN_Rendered_THEN_Disabled_State_Matches(bool isPlayerTurn, bool expectDisabled)
        {
            var cut = Render<GameTile>(p => p
                .Add(x => x.Tile, new Tile())
                .Add(x => x.IsPlayerTurn, isPlayerTurn));

            Assert.Equal(expectDisabled, cut.Find("button").HasAttribute("disabled"));
        }

        [Fact]
        public void GIVEN_Players_Turn_WHEN_Tile_Clicked_THEN_OnSelected_Receives_Tile_Id()
        {
            var tile = new Tile();
            Guid? selected = null;

            var cut = Render<GameTile>(p => p
                .Add(x => x.Tile, tile)
                .Add(x => x.IsPlayerTurn, true)
                .Add(x => x.OnSelected, id => selected = id));

            cut.Find("button").Click();

            Assert.Equal(tile.Id, selected);
        }

        [Fact]
        public void GIVEN_Owned_Tile_WHEN_Players_Turn_THEN_Tile_Is_Disabled()
        {
            var tile = new Tile { OwnedBy = new Player { Name = "c", IsCpu = true } };

            var cut = Render<GameTile>(p => p
                .Add(x => x.Tile, tile)
                .Add(x => x.IsPlayerTurn, true));

            Assert.True(cut.Find("button").HasAttribute("disabled"));
        }
    }
}
