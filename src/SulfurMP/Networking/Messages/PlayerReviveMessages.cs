using System.IO;

namespace SulfurMP.Networking.Messages
{
    public class PlayerReviveRequestMessage : NetworkMessage
    {
        public override MessageType Type => MessageType.PlayerReviveRequest;
        public override bool Reliable => true;

        public ulong TargetSteamId;

        public override void Serialize(BinaryWriter writer)
        {
            writer.Write(TargetSteamId);
        }

        public override void Deserialize(BinaryReader reader)
        {
            TargetSteamId = reader.ReadUInt64();
        }
    }

    public class PlayerReviveApprovalMessage : NetworkMessage
    {
        public override MessageType Type => MessageType.PlayerReviveApproval;
        public override bool Reliable => true;

        public ulong TargetSteamId;

        public override void Serialize(BinaryWriter writer)
        {
            writer.Write(TargetSteamId);
        }

        public override void Deserialize(BinaryReader reader)
        {
            TargetSteamId = reader.ReadUInt64();
        }
    }

    public class PlayerReviveResultMessage : NetworkMessage
    {
        public override MessageType Type => MessageType.PlayerReviveResult;
        public override bool Reliable => true;

        public ulong TargetSteamId;
        public bool Revived;

        public override void Serialize(BinaryWriter writer)
        {
            writer.Write(TargetSteamId);
            writer.Write(Revived);
        }

        public override void Deserialize(BinaryReader reader)
        {
            TargetSteamId = reader.ReadUInt64();
            Revived = reader.ReadBoolean();
        }
    }
}
