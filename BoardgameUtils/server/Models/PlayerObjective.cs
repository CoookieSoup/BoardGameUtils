namespace Server.Models;


public class PlayerObjective
{
    public int Id { get; private set; }
    public int TenantId { get; private set; }
    public Tenant? Tenant { get; private set; }

    public string Title { get; private set; } = "";
    public ObjectiveType Type { get; private set; }

    public int MinPlayers { get; private set; }
    public bool IsChosen { get; private set; }

    public int RoomId { get; private set; }
    public Room? Room { get; private set; }

    public int PlayerId { get; private set; }
    public Player? Player { get; private set; }

    public PlayerObjective(string title, ObjectiveType type, int minPlayers, int playerId, int roomId, int tenantId)
    {
        Title = title;
        Type = type;
        MinPlayers = minPlayers;
        PlayerId = playerId;
        RoomId = roomId;
        TenantId = tenantId;
    }

    public void Choose()
    {
        IsChosen = true;
    }
}
