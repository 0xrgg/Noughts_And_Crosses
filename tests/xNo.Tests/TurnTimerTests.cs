using System.Text.RegularExpressions;

namespace xNo.Tests
{
    public class TurnTimerTests : BaseTestContext
    {
        [Fact]
        public void GIVEN_Not_Started_WHEN_Rendered_THEN_Timer_Hidden()
        {
            var cut = Render<TurnTimer>(p => p.Add(x => x.GameSession, Session));

            Assert.Empty(cut.FindAll(".turn-timer"));
        }

        [Fact]
        public void GIVEN_Cpu_Turn_WHEN_Rendered_THEN_Timer_Hidden()
        {
            do Session.BeginGame(); while (!Session.CurrentPlayerTurn!.IsCpu);

            var cut = Render<TurnTimer>(p => p.Add(x => x.GameSession, Session));

            Assert.Empty(cut.FindAll(".turn-timer"));
        }

        [Fact]
        public void GIVEN_Human_Turn_WHEN_Time_Passes_THEN_Bar_Drains()
        {
            do Session.BeginGame(); while (Session.CurrentPlayerTurn!.IsCpu);

            var cut = Render<TurnTimer>(p => p.Add(x => x.GameSession, Session));

            int Width() => int.Parse(Regex
                .Match(cut.Find(".turn-timer__fill").GetAttribute("style")!, @"width:\s*(\d+)%")
                .Groups[1].Value);

            var first = Width();
            Assert.InRange(first, 90, 100);
            cut.WaitForAssertion(() => Assert.True(Width() < first), TimeSpan.FromSeconds(2));
        }

        [Fact]
        public async Task GIVEN_Rendered_WHEN_Disposed_THEN_Ticking_Stops_Cleanly()
        {
            Render<TurnTimer>(p => p.Add(x => x.GameSession, Session));

            var ex = await Record.ExceptionAsync(async () => await DisposeComponentsAsync());

            Assert.Null(ex);
        }
    }
}
