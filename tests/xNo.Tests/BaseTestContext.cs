using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.FluentUI.AspNetCore.Components;
using xNo.Tests.Fakes;

namespace xNo.Tests
{
    public abstract class BaseTestContext : BunitContext
    {
        protected readonly FakeCpuMoveProvider Cpu = new();
        protected readonly GameSession Session;

        protected BaseTestContext()
        {
            JSInterop.Mode = JSRuntimeMode.Loose;
            Services.AddFluentUIComponents();
            Session = new GameSession(Cpu, NullLogger<GameSession>.Instance);
            Services.AddSingleton(Session);
        }

        // The opening player is random; restart until the one we want goes first.
        protected Task StartGame(IRenderedComponent<GameBoard> cut, bool humanFirst = true) =>
            cut.InvokeAsync(() =>
            {
                do Session.BeginGame(); while (Session.CurrentPlayerTurn!.IsCpu == humanFirst);
            });

        protected static IReadOnlyList<string> Glyphs(IRenderedComponent<GameBoard> cut) =>
            cut.FindAll(".tile-glyph").Select(e => e.TextContent.Trim()).ToList();

        protected static async Task PlayHuman(IRenderedComponent<GameBoard> cut, int index)
        {
            cut.WaitForAssertion(() => Assert.Equal("Your turn", cut.Find(".status").TextContent));
            await cut.FindAll("button.game-tile")[index].ClickAsync(new());
        }
    }
}