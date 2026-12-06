namespace xNo.Core.Services
{
    public interface ICpuMoveProvider
    {
        public Task<Guid> RequestComputerMove(GameSession session, CancellationToken ct);
    }
}
