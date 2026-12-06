using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using xNo.Core.Models;
using xNo.Core.Services;
using static xNo.Core.Services.GameSession;

namespace xNo.Core.Tests
{
    public class GameSessionTests
    {
        /// <summary>CPU provider whose moves are supplied by the test.</summary>
        private sealed class ScriptedCpuMoveProvider : ICpuMoveProvider
        {
            public List<TaskCompletionSource<Guid>> Requests { get; } = new();

            public Task<Guid> RequestComputerMove(IReadOnlyList<Tile> tiles, CancellationToken ct)
            {
                var tcs = new TaskCompletionSource<Guid>();
                lock (Requests) Requests.Add(tcs);
                return tcs.Task;
            }

            public TaskCompletionSource<Guid> Latest
            {
                get { lock (Requests) return Requests[^1]; }
            }
        }

        private readonly ScriptedCpuMoveProvider _cpu = new();
        private readonly FakeTimeProvider _time = new();
        private readonly GameSession _session;

        public GameSessionTests()
        {
            _session = new GameSession(_cpu, NullLogger<GameSession>.Instance, _time);
        }

        private Player Human => _session.Game.GetPlayers().Single(p => !p.IsCpu);
        private Player Cpu => _session.Game.GetPlayers().Single(p => p.IsCpu);
        private Tile TileAt(int index) => _session.Game.Tiles[index];

        /// <summary>Polls until <paramref name="condition"/> holds; continuations may run off the test thread.</summary>
        private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 2000)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException("Condition was not met in time.");
                await Task.Delay(5);
            }
        }

        /// <summary>Plays tile <paramref name="index"/> for whichever player's turn it is.</summary>
        private async Task Play(int index)
        {
            var turnBefore = _session.TurnCount;
            var tileId = TileAt(index).Id;

            if (_session.CurrentPlayerTurn!.IsCpu)
                _cpu.Latest.SetResult(tileId);
            else
                await _session.PlayHumanMove(tileId);

            await WaitUntil(() => _session.TurnCount != turnBefore || _session.Status != GameStatus.InPlay);
        }

        /// <summary>Starts a game, retrying until the human has the opening turn.</summary>
        private void BeginGameWithHumanFirst()
        {
            for (var i = 0; i < 200; i++)
            {
                _session.BeginGame();
                if (_session.CurrentPlayerTurn == Human) return;
            }
            throw new InvalidOperationException("Human never got the opening turn.");
        }

        [Fact]
        public void GIVEN_New_Session_WHEN_Created_THEN_Game_Is_Not_Started()
        {
            Assert.Equal(GameStatus.NotStarted, _session.Status);
            Assert.Null(_session.CurrentPlayerTurn);
            Assert.Null(_session.GameWinner);
        }

        [Fact]
        public void GIVEN_New_Session_WHEN_Game_Begins_THEN_Game_Is_In_Play_On_First_Turn()
        {
            _session.BeginGame();

            Assert.Equal(GameStatus.InPlay, _session.Status);
            Assert.Equal(1, _session.TurnCount);
            Assert.Contains(_session.CurrentPlayerTurn, _session.Game.GetPlayers());
            Assert.All(_session.Game.Tiles, t => Assert.Null(t.OwnedBy));
            Assert.Equal(_time.GetUtcNow(), _session.TurnStartTime);
        }

        [Fact]
        public void GIVEN_Turn_Change_Subscriber_WHEN_Game_Begins_THEN_OnTurnChange_Raised()
        {
            var raised = 0;
            _session.OnTurnChange += () => raised++;

            _session.BeginGame();

            Assert.True(raised > 0);
        }

        [Fact]
        public void GIVEN_New_Session_WHEN_Game_Begins_THEN_Cpu_Asked_Only_If_Cpu_Starts()
        {
            _session.BeginGame();

            var expectedRequests = _session.CurrentPlayerTurn!.IsCpu ? 1 : 0;
            Assert.Equal(expectedRequests, _cpu.Requests.Count);
        }

        [Fact]
        public async Task GIVEN_Moves_Played_WHEN_Game_Begins_Again_THEN_Board_And_Turn_Count_Reset()
        {
            _session.BeginGame();
            await Play(0);

            _session.BeginGame();

            Assert.All(_session.Game.Tiles, t => Assert.Null(t.OwnedBy));
            Assert.Equal(1, _session.TurnCount);
        }

        [Fact]
        public void GIVEN_Two_Players_WHEN_Opening_Turn_Computed_Repeatedly_THEN_Both_Players_Start()
        {
            var seen = new HashSet<Player>();

            for (var i = 0; i < 200 && seen.Count < 2; i++)
            {
                _session.ComputeOpeningTurn();
                seen.Add(_session.CurrentPlayerTurn!);
            }

            Assert.Equal(2, seen.Count);
        }

        [Fact]
        public async Task GIVEN_Human_Turn_WHEN_Empty_Tile_Played_THEN_Tile_Claimed_And_Turn_Passes_To_Cpu()
        {
            BeginGameWithHumanFirst();

            await _session.PlayHumanMove(TileAt(4).Id);

            Assert.Same(Human, TileAt(4).OwnedBy);
            Assert.Same(Cpu, _session.CurrentPlayerTurn);
            Assert.Equal(2, _session.TurnCount);
        }

        [Fact]
        public async Task GIVEN_Human_Turn_WHEN_Tile_Played_THEN_Cpu_Asked()
        {
            BeginGameWithHumanFirst();
            var before = _cpu.Requests.Count;

            await _session.PlayHumanMove(TileAt(0).Id);

            Assert.Equal(before + 1, _cpu.Requests.Count);
        }

        [Fact]
        public async Task GIVEN_Cpu_Turn_WHEN_Empty_Tile_Played_THEN_Tile_Claimed_And_Turn_Passes_To_Human()
        {
            BeginGameWithHumanFirst();
            await Play(0);   // human

            await Play(8);   // cpu

            Assert.Same(Cpu, TileAt(8).OwnedBy);
            Assert.Same(Human, _session.CurrentPlayerTurn);
            Assert.Equal(3, _session.TurnCount);
        }

        [Fact]
        public async Task GIVEN_Occupied_Tile_WHEN_Human_Plays_It_THEN_Move_Rejected_And_Turn_Kept()
        {
            BeginGameWithHumanFirst();
            await Play(0);   // human
            await Play(4);   // cpu
            var turn = _session.TurnCount;

            await _session.PlayHumanMove(TileAt(4).Id);

            Assert.Same(Cpu, TileAt(4).OwnedBy);
            Assert.Same(Human, _session.CurrentPlayerTurn);
            Assert.Equal(turn, _session.TurnCount);
        }

        [Fact]
        public async Task GIVEN_Turn_Change_Subscriber_WHEN_Move_Played_THEN_OnTurnChange_Raised()
        {
            BeginGameWithHumanFirst();
            var raised = 0;
            _session.OnTurnChange += () => raised++;

            await _session.PlayHumanMove(TileAt(0).Id);

            Assert.True(raised > 0);
        }

        [Fact]
        public async Task GIVEN_Game_In_Play_WHEN_Opener_Completes_Row_THEN_Opener_Wins()
        {
            _session.BeginGame();
            var opener = _session.CurrentPlayerTurn!;
            var gameEnded = 0;
            _session.OnGameEnd += () => gameEnded++;

            foreach (var i in new[] { 0, 3, 1, 4, 2 })
                await Play(i);

            Assert.Equal(GameStatus.Won, _session.Status);
            Assert.Same(opener, _session.GameWinner);
            Assert.Equal(1, opener.Wins);
            Assert.Equal(1, _session.RoundCount);
            Assert.Equal(1, gameEnded);
        }

        [Fact]
        public async Task GIVEN_Game_In_Play_WHEN_Game_Won_THEN_Turn_Does_Not_Pass()
        {
            _session.BeginGame();
            var opener = _session.CurrentPlayerTurn!;

            foreach (var i in new[] { 0, 3, 1, 4, 2 })
                await Play(i);

            Assert.Same(opener, _session.CurrentPlayerTurn);
            Assert.Equal(5, _session.TurnCount);
        }

        [Fact]
        public async Task GIVEN_Game_In_Play_WHEN_Opener_Completes_Diagonal_THEN_Opener_Wins()
        {
            _session.BeginGame();
            var opener = _session.CurrentPlayerTurn!;

            foreach (var i in new[] { 2, 0, 4, 1, 6 })
                await Play(i);

            Assert.Equal(GameStatus.Won, _session.Status);
            Assert.Same(opener, _session.GameWinner);
        }

        [Fact]
        public async Task GIVEN_Game_In_Play_WHEN_Board_Fills_With_No_Line_THEN_Game_Is_Draw()
        {
            _session.BeginGame();
            var gameEnded = 0;
            _session.OnGameEnd += () => gameEnded++;

            // X O X
            // X O O
            // O X X
            foreach (var i in new[] { 0, 1, 2, 4, 3, 5, 7, 6, 8 })
                await Play(i);

            Assert.Equal(GameStatus.Draw, _session.Status);
            Assert.Null(_session.GameWinner);
            Assert.All(_session.Game.GetPlayers(), p => Assert.Equal(0, p.Wins));
            Assert.Equal(1, _session.RoundCount);
            Assert.Equal(1, gameEnded);
        }

        [Fact]
        public async Task GIVEN_Eight_Tiles_Filled_WHEN_Last_Tile_Completes_Line_THEN_Game_Is_Win_Not_Draw()
        {
            _session.BeginGame();
            var opener = _session.CurrentPlayerTurn!;

            // O O X
            // X O X
            // O X X   <- opener (X) completes the 2-5-8 column with the 9th move
            foreach (var i in new[] { 2, 0, 3, 1, 5, 4, 7, 6, 8 })
                await Play(i);

            Assert.Equal(GameStatus.Won, _session.Status);
            Assert.Same(opener, _session.GameWinner);
        }

        [Fact]
        public async Task GIVEN_Game_Won_WHEN_Another_Move_Played_THEN_Move_Ignored()
        {
            _session.BeginGame();
            foreach (var i in new[] { 0, 3, 1, 4, 2 })
                await Play(i);

            await _session.PlayHumanMove(TileAt(8).Id);

            Assert.Null(TileAt(8).OwnedBy);
        }

        [Fact]
        public async Task GIVEN_Human_Won_First_Round_WHEN_Human_Wins_Second_Round_THEN_Wins_Accumulate()
        {
            BeginGameWithHumanFirst();
            foreach (var i in new[] { 0, 3, 1, 4, 2 })
                await Play(i);

            BeginGameWithHumanFirst();
            foreach (var i in new[] { 6, 0, 7, 1, 8 })
                await Play(i);

            Assert.Equal(2, Human.Wins);
            Assert.Equal(2, _session.RoundCount);
        }

        [Fact]
        public void GIVEN_Turn_Started_WHEN_Clock_Advances_THEN_Turn_Time_Remaining_Counts_Down()
        {
            _session.BeginGame();
            Assert.Equal(_session.Game.TurnLength, _session.TurnTimeRemaining);

            _time.Advance(TimeSpan.FromSeconds(2));

            Assert.Equal(_session.Game.TurnLength - TimeSpan.FromSeconds(2), _session.TurnTimeRemaining);
        }

        [Fact]
        public void GIVEN_Turn_Started_Long_Ago_WHEN_Time_Remaining_Read_THEN_Zero_Not_Negative()
        {
            _session.TurnStartTime = _time.GetUtcNow() - TimeSpan.FromMinutes(1);

            var remaining = _session.TurnTimeRemaining;

            Assert.Equal(TimeSpan.Zero, remaining);
        }

        [Fact]
        public async Task GIVEN_Human_Turn_WHEN_Timer_Expires_Without_Move_THEN_Turn_Passes_To_Cpu()
        {
            BeginGameWithHumanFirst();

            _time.Advance(_session.Game.TurnLength);
            await WaitUntil(() => _session.TurnCount == 2);

            Assert.Same(Cpu, _session.CurrentPlayerTurn);
            Assert.All(_session.Game.Tiles, t => Assert.Null(t.OwnedBy));
        }

        [Fact]
        public void GIVEN_Human_Turn_WHEN_Clock_Stops_Just_Before_Timeout_THEN_Turn_Does_Not_Pass()
        {
            BeginGameWithHumanFirst();

            _time.Advance(_session.Game.TurnLength - TimeSpan.FromMilliseconds(1));

            Assert.Equal(1, _session.TurnCount);
            Assert.Same(Human, _session.CurrentPlayerTurn);
        }

        [Fact]
        public async Task GIVEN_Cpu_Turn_WHEN_Player_Turn_Length_Elapses_THEN_Turn_Not_Passed()
        {
            BeginGameWithHumanFirst();
            await Play(0);   // human -> cpu's turn

            _time.Advance(_session.Game.TurnLength);
            await Task.Delay(50);

            Assert.Equal(2, _session.TurnCount);
            Assert.Same(Cpu, _session.CurrentPlayerTurn);
        }

        [Fact]
        public async Task GIVEN_Turn_Partly_Elapsed_WHEN_Move_Played_THEN_Turn_Timer_Resets()
        {
            BeginGameWithHumanFirst();
            _time.Advance(TimeSpan.FromSeconds(3));

            await _session.PlayHumanMove(TileAt(0).Id);

            Assert.Equal(_time.GetUtcNow(), _session.TurnStartTime);
            Assert.Equal(_session.Game.TurnLength, _session.TurnTimeRemaining);

            // The first turn's timer must not fire and skip the CPU's turn.
            _time.Advance(TimeSpan.FromSeconds(2));
            await Task.Delay(50);
            Assert.Equal(2, _session.TurnCount);
        }

        [Fact]
        public async Task GIVEN_Cpu_Turn_Timed_Out_WHEN_Late_Cpu_Move_Arrives_THEN_Move_Ignored()
        {
            BeginGameWithHumanFirst();
            await Play(0);   // human -> cpu's turn
            var lateCpuMove = _cpu.Latest;
            _time.Advance(_session.Game.CpuTurnLength);
            await WaitUntil(() => _session.TurnCount == 3);

            lateCpuMove.SetResult(TileAt(4).Id);
            await Task.Delay(50);

            Assert.Null(TileAt(4).OwnedBy);
            Assert.Same(Human, _session.CurrentPlayerTurn);
            Assert.Equal(3, _session.TurnCount);
        }
    }
}
