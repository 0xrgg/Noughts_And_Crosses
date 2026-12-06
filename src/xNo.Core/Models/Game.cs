namespace xNo.Core.Models
{
    public class Game
    {
        public Game()
        {
            InitializeTiles();
        }

        private void InitializeTiles()
        {
            Tiles = Enumerable.Range(0, 9)
                .Select(i => new Tile { Index = i })
                .ToArray();
        }

        public Tile[] Tiles { get; private set; } = new Tile[9];

        private readonly Player[] Players = {
            new Player() { Name = "Player" },
            new Player() { Name = "Computer", IsCpu = true } 
        };

        public Player[] GetPlayers() => Players;

        public readonly TimeSpan TurnLength = TimeSpan.FromSeconds(5);

        // Longer than TurnLength to allow for a slow or retried external call.
        public readonly TimeSpan CpuTurnLength = TimeSpan.FromSeconds(30);

        public bool TrySetTileOwner(Guid tileId, Player? newOwner)
        {
            var selectedTile = Tiles.First(x => x.Id == tileId);

            if (selectedTile.OwnedBy is not null)
            {
                return false;
            }

            selectedTile.OwnedBy = newOwner;

            return true;
        }

        private static readonly int[][] WinningLines =
        [
            [0, 1, 2], [3, 4, 5], [6, 7, 8],   // rows
            [0, 3, 6], [1, 4, 7], [2, 5, 8],   // columns
            [0, 4, 8], [2, 4, 6]               // diagonals
        ];

        public Player? GetWinner()
        {
            foreach (var line in WinningLines)
            {
                var owner = Tiles[line[0]].OwnedBy;

                if (owner is not null &&
                    Tiles[line[1]].OwnedBy == owner &&
                    Tiles[line[2]].OwnedBy == owner)
                {
                    return owner;
                }
            }

            return null;
        }
        public bool IsDraw => GetWinner() is null && Tiles.All(t => t.OwnedBy is not null);

        public void RegisterWin(Player player)
        {
            var targetPlayer = Players.First(x => x.Id == player.Id);
            ++targetPlayer.Wins;
        }

        public void Reset()
        {
            InitializeTiles();
        }
    }


}
