namespace xNo.Core.Models
{
    public class Tile
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public int Index { get; set; }
        public Player? OwnedBy { get; set; }
    }


}
