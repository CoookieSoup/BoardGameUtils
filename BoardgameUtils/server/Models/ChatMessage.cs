namespace Server.Models;

public class ChatMessage
{
    public int Id { get; private set; }
    public int TenantId { get; private set; }
    public Tenant? Tenant { get; private set; }
    public string Text { get; private set; } = "";
    public DateTime SentAt { get; private set; }

    public int RoomId { get; private set; }
    public Room? Room { get; private set; }

    public int PlayerId { get; private set; }
    public Player? Player { get; private set; }

    public int? RecipientId { get; private set; }
    public Player? Recipient { get; private set; }

    public ChatMessage(string text, DateTime sentAt, int playerId, int? recipientId, int roomId, int tenantId)
    {
        Text = text;
        SentAt = sentAt;
        PlayerId = playerId;
        RecipientId = recipientId;
        RoomId = roomId;
        TenantId = tenantId;
    }
}
