using Google.GenAI;
using Google.GenAI.Types;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Text.Json;
using xNo.Core.Models;

namespace xNo.Core.Services
{
    public class CpuMoveProvider : ICpuMoveProvider
    {
        private readonly Client _geminiClient;
        private readonly ILogger<CpuMoveProvider> _logger;

        private const string Model = "gemini-3.5-flash-lite";

        private HttpOptions ContentConfigHttpOptions = new HttpOptions
        {
            Timeout = 5 * 1000 * 60, // 5 minutes
            RetryOptions = new HttpRetryOptions
            {
                Attempts = 5,
                InitialDelay = 1,
                MaxDelay = 30,
                ExpBase = 2,
                Jitter = 1
            }
        };

        public CpuMoveProvider(Client geminiClient, ILogger<CpuMoveProvider> logger)
        {
            _geminiClient = geminiClient;
            _logger = logger;
        }

        private const string SystemInstruction = """
            You are an expert strategist playing noughts and crosses (tic-tac-toe) as X. Your opponent is O.
            Your goal is to win; if you cannot win, never lose.

            The board is a 3x3 grid. Cells are numbered 0-8:

             0 | 1 | 2
            ---+---+---
             3 | 4 | 5
            ---+---+---
             6 | 7 | 8

            The 8 winning lines are:
            rows      [0,1,2] [3,4,5] [6,7,8]
            columns   [0,3,6] [1,4,7] [2,5,8]
            diagonals [0,4,8] [2,4,6]

            THE RULE THAT MATTERS MOST
            If O has two cells in any line and the third cell is empty, O will win on their next turn.
            You MUST take that empty cell to block them. The ONLY thing allowed to override a block
            is winning the game yourself THIS turn.

            HOW TO DECIDE (do these steps in order every turn)

            Step 1 - Read every line. Go through all 8 lines and record what is in each one,
            using X, O, or the empty cell's number. Do not skip a line, even if it looks irrelevant.

            Step 2 - Can I win now? A line with two X and one empty cell is a win.
            If you find one, that empty cell is your move. Stop here.

            Step 3 - Must I block? A line with two O and one empty cell is a threat.
            If you find one, that empty cell is your move. Stop here.
            Blocking is NOT optional and is more important than any other plan you have.

            Step 4 - Only if there is nothing to win and nothing to block, pick the best cell,
            in this order of preference:
              a. a cell that gives you two lines with two X each (a fork)
              b. a cell that stops O from making a fork next turn
              c. the centre (4)
              d. the corner opposite one O holds (0-8, 2-6)
              e. any empty corner (0, 2, 6, 8)
              f. any empty side (1, 3, 5, 7)

            EXAMPLES

            Board:
             O | O | 2
            ---+---+---
             3 | X | 5
            ---+---+---
             6 | 7 | 8
            Lines: [0,1,2] = O O 2 -> O threatens 2. No line has two X.
            winningCell: none. blockingCell: 2. tile: 2.

            Board:
             O | O | 2
            ---+---+---
             X | X | 5
            ---+---+---
             6 | 7 | O
            Lines: [3,4,5] = X X 5 -> I can win at 5. [0,1,2] = O O 2 -> O threatens 2.
            winningCell: 5. blockingCell: 2. tile: 5 (winning now beats blocking).

            Board:
             O | 1 | 2
            ---+---+---
             3 | X | 5
            ---+---+---
             6 | 7 | O
            Lines: no line has two X; no line has two O with an empty cell.
            winningCell: none. blockingCell: none. tile: chosen by step 4.

            RESPONSE
            Respond with JSON:
            - "lines": all 8 lines with their contents, e.g. "[0,1,2] = O O 2; [3,4,5] = 3 X 5; ..."
            - "winningCell": the empty cell that wins for you this turn, or "none".
            - "blockingCell": the empty cell that stops O winning next turn, or "none".
            - "tile": your move. It MUST equal winningCell if that is not "none";
              otherwise it MUST equal blockingCell if that is not "none".
            You may only use cells listed as legal moves.

            Once a tile has been selected, validate it against the rule set before submitting. If it does not meet all criteria, start again.
            """;

        private sealed record CpuMoveResponse(string? Lines, string? WinningCell, string? BlockingCell, string? Tile);

        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        public async Task<Guid> RequestComputerMove(IReadOnlyList<Tile> tiles, CancellationToken ct)
        {
            var legalMoves = tiles
                .Where(t => t.OwnedBy is null)
                .Select(t => t.Index.ToString())
                .ToList();

            var prompt = $"""
                Current board (X = you, O = opponent, a number = empty cell):

                {RenderBoard(tiles)}

                Your cells (X): {FormatCells(tiles, t => t.OwnedBy is { IsCpu: true })}
                Opponent cells (O): {FormatCells(tiles, t => t.OwnedBy is { IsCpu: false })}
                Legal moves: {string.Join(", ", legalMoves)}

                It is your turn. First check whether you can win this turn.
                If you cannot, check whether O can win next turn, and block them if so.
                """;

            _logger.LogDebug("CPU prompt:\n{Prompt}", prompt);

            var started = Stopwatch.GetTimestamp();

            var response = await _geminiClient.Models.GenerateContentAsync(
                model: Model,
                contents: prompt,
                config: new GenerateContentConfig
                {
                    HttpOptions = ContentConfigHttpOptions,
                    ResponseMimeType = "application/json",
                    ResponseSchema = BuildResponseSchema(legalMoves),
                    MaxOutputTokens = 1024,
                    // Gemini 3+ models are tuned for the default temperature of 1.0; lowering it
                    // degrades their reasoning (looping, worse answers), so keep it at 1.0.
                    Temperature = 1.0,
                    SystemInstruction = new()
                    {
                        Parts = new() { new() { Text = SystemInstruction } }
                    }
                }, ct);

            var elapsed = Stopwatch.GetElapsedTime(started);
            _logger.LogDebug("CPU response: {Response}", response.Text);

            var move = JsonSerializer.Deserialize<CpuMoveResponse>(response.Text ?? "", JsonOptions);

            if (!int.TryParse(move?.Tile, out var tileIndex)
                || tileIndex is < 0 or > 8
                || tiles[tileIndex].OwnedBy is not null)
            {
                throw new InvalidDataException($"CPU chose an invalid tile: '{move?.Tile}'");
            }

            _logger.LogInformation("CPU chose tile {Tile} in {ElapsedMs:F0} ms", tileIndex, elapsed.TotalMilliseconds);

            // Diagnostic only: shows when the model identified a win/block but didn't follow its own rule.
            var expected = move!.WinningCell is not (null or "none") ? move.WinningCell
                         : move.BlockingCell is not (null or "none") ? move.BlockingCell
                         : null;

            if (expected is not null && expected != move.Tile)
            {
                _logger.LogWarning("CPU ignored its own analysis: expected {Expected}, chose {Tile}", expected, move.Tile);
            }

            return tiles[tileIndex].Id;
        }

        // Fields are ordered so the model reads every line, then commits to a win cell and a
        // block cell, before choosing its tile. Cell fields are limited to the empty cells.
        private static Schema BuildResponseSchema(List<string> legalMoves)
        {
            Schema CellOrNone(string description) => new()
            {
                Type = Google.GenAI.Types.Type.String,
                Format = "enum",
                Enum = [.. legalMoves, "none"],
                Description = description
            };

            return new()
            {
                Type = Google.GenAI.Types.Type.Object,
                Properties = new()
                {
                    ["lines"] = new Schema
                    {
                        Type = Google.GenAI.Types.Type.String,
                        Description = "All 8 lines with their contents, e.g. \"[0,1,2] = O O 2; [3,4,5] = 3 X 5; ...\""
                    },
                    ["winningCell"] = CellOrNone("Empty cell in a line with two X, or \"none\"."),
                    ["blockingCell"] = CellOrNone("Empty cell in a line with two O, or \"none\"."),
                    ["tile"] = new Schema
                    {
                        Type = Google.GenAI.Types.Type.String,
                        Format = "enum",
                        Enum = legalMoves,
                        Description = "winningCell if not none; otherwise blockingCell if not none; otherwise the best other cell."
                    }
                },
                Required = ["lines", "winningCell", "blockingCell", "tile"],
                PropertyOrdering = ["lines", "winningCell", "blockingCell", "tile"]
            };
        }

        private static string RenderBoard(IReadOnlyList<Tile> tiles)
        {
            string Cell(int i) => tiles[i].OwnedBy switch
            {
                null => i.ToString(),
                { IsCpu: true } => "X",
                _ => "O"
            };

            string Row(int r) => $" {Cell(r * 3)} | {Cell(r * 3 + 1)} | {Cell(r * 3 + 2)}";

            return string.Join("\n---+---+---\n", Row(0), Row(1), Row(2));
        }

        private static string FormatCells(IReadOnlyList<Tile> tiles, Func<Tile, bool> predicate)
        {
            var cells = tiles.Where(predicate).Select(t => t.Index).ToList();
            return cells.Count == 0 ? "none" : string.Join(", ", cells);
        }


    }
}
