using Microsoft.Extensions.Logging;
using xNo.Core.Models;

namespace xNo.Core.Services
{
    public class GameSession
    {
        private readonly ICpuMoveProvider _cpuMoveProvider;
        private readonly ILogger<GameSession> _logger;
        private readonly SemaphoreSlim _gate = new(1, 1);

        public event Action? OnTurnChange;
        public event Action? OnGameEnd;

        public Game Game { get; private set; } = new();

        public Player? CurrentPlayerTurn { get; private set; }

        public Player? GameWinner { get; private set; }

        private CancellationTokenSource? cts;
        public DateTimeOffset TurnStartTime { get; set; }

        public enum GameStatus { NotStarted, InPlay, Won, Draw }

        public GameStatus Status { get; private set; } = GameStatus.NotStarted;

        public int TurnCount;

        public int RoundCount;

        /// <summary>Clock used for turn timing. Defaults to <see cref="TimeProvider.System"/>.</summary>
        public TimeProvider TimeProvider { get; }

        /// <summary>Time left in the current turn, never negative.</summary>
        public TimeSpan TurnTimeRemaining
        {
            get
            {
                var left = Game.TurnLength - (TimeProvider.GetUtcNow() - TurnStartTime);
                return left > TimeSpan.Zero ? left : TimeSpan.Zero;
            }
        }

        public GameSession(ICpuMoveProvider cpuMoveProvider, ILogger<GameSession> logger, TimeProvider? timeProvider = null)
        {
            _cpuMoveProvider = cpuMoveProvider;
            _logger = logger;
            TimeProvider = timeProvider ?? TimeProvider.System;
        }

        public void BeginGame()
        {
            TurnCount = 0;
            Game.Reset();

            ComputeOpeningTurn();

            Status = GameStatus.InPlay;

            _logger.LogInformation("Round {Round} started; {Player} goes first", RoundCount + 1, CurrentPlayerTurn!.Name);

            BeginTurn();

            OnTurnChange?.Invoke();
        }

        public void ProcessMove(Guid tileId)
        {
            var selectedTile = Game.Tiles.First(t => t.Id  == tileId);

            selectedTile.OwnedBy = CurrentPlayerTurn;

            ChangeTurn();
        }

        private void BeginTurn()
        {
            cts?.Cancel();
            cts?.Dispose();
            cts = new();

            TurnStartTime = TimeProvider.GetUtcNow();
            var turn = ++TurnCount;

            _ = RunTurnTimer(turn, cts.Token);

            if (CurrentPlayerTurn is { IsCpu: true })
            {
                _ = PlayCpuTurn(turn, cts.Token);
            }

            OnTurnChange?.Invoke();
        }

        private async Task PlayCpuTurn(int turn, CancellationToken ct)
        {
            try
            {
                var tileId = await _cpuMoveProvider.RequestComputerMove(Game.Tiles, ct);
                await EndTurnAsync(turn, tileId);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                _logger.LogInformation("CPU move for turn {Turn} was cancelled", turn);
            }
            catch (Exception ex)
            {
                // The turn timer passes the turn once CpuTurnLength elapses.
                _logger.LogError(ex, "CPU move failed on turn {Turn}", turn);
            }
        }

        public void ComputeOpeningTurn()
        {
            int selectedPlayerIndex = Random.Shared.Next(2);

            CurrentPlayerTurn = Game.GetPlayers()[selectedPlayerIndex];

        }

        public void ChangeTurn()
        {
            CurrentPlayerTurn = Game.GetPlayers().First(x => x.Id != CurrentPlayerTurn!.Id);
        }

        public async Task RunTurnTimer(int turn, CancellationToken ct)
        {
            try
            {
                // grant the CPU a longer turn time, to account for any failed external calls that could occur 
                await Task.Delay(CurrentPlayerTurn!.IsCpu ? Game.CpuTurnLength : TurnTimeRemaining, TimeProvider, ct);

                _logger.LogInformation("{Player} ran out of time on turn {Turn}", CurrentPlayerTurn.Name, turn);
                await EndTurnAsync(turn, move: null);
            }
            catch (OperationCanceledException) { }   // turn ended by player/cpu action
            catch (Exception ex)
            {
                _logger.LogError(ex, "Turn timer failed on turn {Turn}", turn);
            }
        }

        public async Task PlayHumanMove(Guid tileId) => await EndTurnAsync(TurnCount, tileId);

        private async Task EndTurnAsync(int turn, Guid? move)
        {
            await _gate.WaitAsync();

            try
            {
                if (Status is not GameStatus.InPlay) return; // accept moves only when game is in play

                if (turn != TurnCount) return;   // this turn has already ended

                if (move is { } tildId && !Game.TrySetTileOwner(move.Value, CurrentPlayerTurn!))
                {
                    _logger.LogDebug("{Player} tried to play an occupied tile on turn {Turn}", CurrentPlayerTurn!.Name, turn);
                    return; // prevents an occupited tile from being overwritten
                }

                var winner = Game.GetWinner();

                if (winner is not null)
                {
                    Status = GameStatus.Won;
                    GameWinner = winner;
                    Game.RegisterWin(winner);
                }
                else if (Game.IsDraw)
                {
                    Status = GameStatus.Draw;
                }

                if (Status is GameStatus.Won or GameStatus.Draw)
                {
                    if (winner is not null)
                        _logger.LogInformation("Round {Round} won by {Player} on turn {Turn}", RoundCount + 1, winner.Name, turn);
                    else
                        _logger.LogInformation("Round {Round} ended in a draw", RoundCount + 1);

                    cts?.Cancel();
                    OnGameEnd?.Invoke();
                    RoundCount++;
                    return;
                }

                ChangeTurn();

                BeginTurn();
            }
            finally { _gate.Release(); }
        }

    }
}
