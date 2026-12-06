using xNo.Core.Models;

namespace xNo.Core.Services
{
    public interface ICpuMoveProvider
    {
        public Task<Guid> RequestComputerMove(IReadOnlyList<Tile> tiles, CancellationToken ct);
    }
}
