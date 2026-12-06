namespace xNo.Tests
{
    public class GameBoardTests : BaseTestContext
    {
        [Fact]
        public void GIVEN_Not_Started_WHEN_Rendered_THEN_Idle_Board_Shown()
        {
            var cut = Render<GameBoard>();

            Assert.Equal(9, cut.FindAll("button.game-tile").Count);
            Assert.All(cut.FindAll("button.game-tile"), b => Assert.True(b.HasAttribute("disabled")));
            Assert.Equal("Ready when you are", cut.Find(".status").TextContent);
            Assert.Contains("Start", cut.Find("fluent-button").TextContent);
            Assert.Contains("You 0", cut.Find(".board-header").TextContent);
            Assert.Empty(cut.FindAll(".turn-timer"));
        }

        [Fact]
        public async Task GIVEN_Human_Starts_WHEN_Game_Begins_THEN_Tiles_Enabled_And_Start_Hidden()
        {
            var cut = Render<GameBoard>();
            await StartGame(cut);

            cut.WaitForAssertion(() =>
            {
                Assert.Equal("Your turn", cut.Find(".status").TextContent);
                Assert.All(cut.FindAll("button.game-tile"), b => Assert.False(b.HasAttribute("disabled")));
                Assert.Empty(cut.FindAll("fluent-button"));
                Assert.NotEmpty(cut.FindAll(".turn-timer"));
            });
        }

        [Fact]
        public async Task GIVEN_Cpu_Starts_WHEN_Game_Begins_THEN_Tiles_Disabled_And_Thinking_Shown()
        {
            var cut = Render<GameBoard>();
            await StartGame(cut, humanFirst: false);

            cut.WaitForAssertion(() =>
            {
                Assert.True(Cpu.IsThinking);
                Assert.Equal("CPU is thinking…", cut.Find(".status").TextContent);
                Assert.All(cut.FindAll("button.game-tile"), b => Assert.True(b.HasAttribute("disabled")));
                Assert.Empty(cut.FindAll(".turn-timer"));
            });
        }

        [Fact]
        public async Task GIVEN_Human_Turn_WHEN_Tile_Clicked_THEN_O_Placed_And_Cpu_Asked()
        {
            var cut = Render<GameBoard>();
            await StartGame(cut);
            var callsBefore = Cpu.CallCount;

            await PlayHuman(cut, 4);

            cut.WaitForAssertion(() =>
            {
                Assert.Equal("O", Glyphs(cut)[4]);
                Assert.Equal("CPU is thinking…", cut.Find(".status").TextContent);
                Assert.Equal(callsBefore + 1, Cpu.CallCount);
            });
        }

        [Fact]
        public async Task GIVEN_Cpu_Thinking_WHEN_Move_Completes_THEN_X_Placed_And_Turn_Returns()
        {
            var cut = Render<GameBoard>();
            await StartGame(cut);
            await PlayHuman(cut, 0);

            Cpu.CompleteMove(8);

            cut.WaitForAssertion(() =>
            {
                Assert.Equal("X", Glyphs(cut)[8]);
                Assert.Equal("Your turn", cut.Find(".status").TextContent);
            });
        }

        [Fact]
        public async Task GIVEN_Human_Completes_Row_WHEN_Last_Tile_Played_THEN_Win_Shown_And_Scored()
        {
            var cut = Render<GameBoard>();
            await StartGame(cut);

            await PlayHuman(cut, 0); Cpu.CompleteMove(3);
            await PlayHuman(cut, 1); Cpu.CompleteMove(4);
            await PlayHuman(cut, 2);

            cut.WaitForAssertion(() =>
            {
                Assert.Equal("You win!", cut.Find(".status").TextContent);
                Assert.Contains("You 1", cut.Find(".board-header").TextContent);
                Assert.Contains("Play again", cut.Find("fluent-button").TextContent);
                Assert.All(cut.FindAll("button.game-tile"), b => Assert.True(b.HasAttribute("disabled")));
            });
        }

        [Fact]
        public async Task GIVEN_Cpu_Completes_Column_WHEN_Move_Lands_THEN_Cpu_Wins_Shown()
        {
            var cut = Render<GameBoard>();
            await StartGame(cut);

            await PlayHuman(cut, 1); Cpu.CompleteMove(0);
            await PlayHuman(cut, 2); Cpu.CompleteMove(3);
            await PlayHuman(cut, 5); Cpu.CompleteMove(6);

            cut.WaitForAssertion(() =>
            {
                Assert.Equal("CPU wins", cut.Find(".status").TextContent);
                Assert.Contains("1 CPU", cut.Find(".board-header").TextContent);
            });
        }

        [Fact]
        public async Task GIVEN_No_Line_Formed_WHEN_Board_Full_THEN_Draw_Shown()
        {
            var cut = Render<GameBoard>();
            await StartGame(cut);

            // O X O / O X X / X O O
            int[] human = [0, 2, 3, 7, 8], cpu = [1, 4, 5, 6];
            for (var i = 0; i < cpu.Length; i++)
            {
                await PlayHuman(cut, human[i]);
                Cpu.CompleteMove(cpu[i]);
            }
            await PlayHuman(cut, human[^1]);

            cut.WaitForAssertion(() => Assert.Equal("It's a draw", cut.Find(".status").TextContent));
        }

        [Fact]
        public async Task GIVEN_Game_Won_WHEN_Play_Again_Clicked_THEN_Board_Cleared_And_Score_Kept()
        {
            var cut = Render<GameBoard>();
            await StartGame(cut);
            await PlayHuman(cut, 0); Cpu.CompleteMove(3);
            await PlayHuman(cut, 1); Cpu.CompleteMove(4);
            await PlayHuman(cut, 2);
            cut.WaitForAssertion(() => cut.Find("fluent-button"));

            cut.Find("fluent-button").Click();

            cut.WaitForAssertion(() =>
            {
                Assert.All(Glyphs(cut), g => Assert.Equal("", g));
                Assert.Contains("You 1", cut.Find(".board-header").TextContent);
            });
        }

        [Fact]
        public async Task GIVEN_Occupied_Tile_WHEN_Clicked_THEN_Nothing_Changes()
        {
            var cut = Render<GameBoard>();
            await StartGame(cut);
            await PlayHuman(cut, 0); Cpu.CompleteMove(4);
            cut.WaitForAssertion(() => Assert.Equal("Your turn", cut.Find(".status").TextContent));
            var calls = Cpu.CallCount;

            cut.FindAll("button.game-tile")[4].Click();

            Assert.Equal("X", Glyphs(cut)[4]);
            Assert.Equal("Your turn", cut.Find(".status").TextContent);
            Assert.Equal(calls, Cpu.CallCount);
        }

        [Fact]
        public async Task GIVEN_Board_Disposed_WHEN_Session_Raises_Events_THEN_No_Exception()
        {
            var cut = Render<GameBoard>();
            await DisposeComponentsAsync();

            var ex = await Record.ExceptionAsync(() => cut.InvokeAsync(Session.BeginGame));

            Assert.Null(ex);
        }
    }
}
