using System.Collections.Generic;
using System.IO;

public static class Serializer
{
    public static byte[] Serialize(ShotDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(dto.input);
        writer.Write(dto.tick);
        writer.Write(dto.x);
        writer.Write(dto.y);
        writer.Write(dto.dirX);
        writer.Write(dto.dirY);

        return stream.ToArray();
    }

    public static ShotDTO DeserializeShot(byte[] data)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        ShotDTO dto = new ShotDTO();

        dto.input = reader.ReadInt32();
        dto.tick = reader.ReadSingle();
        dto.x = reader.ReadSingle();
        dto.y = reader.ReadSingle();
        dto.dirX = reader.ReadSingle();
        dto.dirY = reader.ReadSingle();

        return dto;
    }

    public static byte[] Serialize(ShotResultDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(dto.shooterId);
        writer.Write(dto.targetId);
        writer.Write(Serialize(dto.shot));

        return stream.ToArray();
    }

    public static ShotResultDTO DeserializeShotResult(byte[] data)
    {
        MemoryStream stream = new MemoryStream(data);
        BinaryReader reader = new BinaryReader(stream);
        ShotResultDTO dto = new ShotResultDTO();

        dto.shooterId = reader.ReadInt32();
        dto.targetId = reader.ReadInt32();
        dto.shot = DeserializeShot(reader.ReadBytes((int)(stream.Length - stream.Position)));

        return dto;
    }

    public static byte[] Serialize(InputDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(dto.number);
        writer.Write((byte)dto.key);
        writer.Write(dto.finished);

        return stream.ToArray();
    }

    public static InputDTO DeserializeInput(byte[] data)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        InputDTO dto = new InputDTO();

        dto.number = reader.ReadInt32();
        dto.key = (ClimberKey)reader.ReadByte();
        dto.finished = reader.ReadBoolean();

        return dto;
    }

    public static byte[] Serialize(GameStartDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(dto.seed);
        writer.Write(dto.timeLeft);
        writer.Write(dto.yourId);

        return stream.ToArray();
    }

    public static GameStartDTO DeserializeGameStart(byte[] data)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        GameStartDTO dto = new GameStartDTO();

        dto.seed = reader.ReadInt32();
        dto.timeLeft = reader.ReadSingle();
        dto.yourId = reader.ReadInt32();

        return dto;
    }

    public static byte[] Serialize(ReadyDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(dto.seed);

        return stream.ToArray();
    }

    public static ReadyDTO DeserializeReady(byte[] data)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        ReadyDTO dto = new ReadyDTO();

        dto.seed = reader.ReadInt32();

        return dto;
    }

    public static byte[] Serialize(GameOverDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(dto.seed);
        writer.Write(dto.results.Count);
        foreach (ResultDTO result in dto.results)
        {
            writer.Write(result.name);
            writer.Write(result.metres);
        }

        return stream.ToArray();
    }

    public static GameOverDTO DeserializeGameOver(byte[] data)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        GameOverDTO dto = new GameOverDTO();
        dto.results = new List<ResultDTO>();

        dto.seed = reader.ReadInt32();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            ResultDTO result = new ResultDTO();
            result.name = reader.ReadString();
            result.metres = reader.ReadInt32();
            dto.results.Add(result);
        }

        return dto;
    }

    public static byte[] Serialize(PlayerDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(dto.playerName);
        writer.Write(dto.color);

        return stream.ToArray();
    }

    public static PlayerDTO DeserializePlayer(byte[] data)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        PlayerDTO dto = new PlayerDTO();

        dto.playerName = reader.ReadString();
        dto.color = reader.ReadByte();

        return dto;
    }

    public static byte[] Serialize(List<PlayerDTO> players)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write((byte)players.Count);
        foreach (PlayerDTO player in players)
        {
            writer.Write(player.playerName);
            writer.Write(player.color);
        }

        return stream.ToArray();
    }

    public static List<PlayerDTO> DeserializePlayerList(byte[] data)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        List<PlayerDTO> players = new List<PlayerDTO>();

        int count = reader.ReadByte();
        for (int i = 0; i < count; i++)
            players.Add(new PlayerDTO { playerName = reader.ReadString(), color = reader.ReadByte() });

        return players;
    }

    public static byte[] Serialize(HelloDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(dto.version);
        writer.Write(Serialize(dto.player));

        return stream.ToArray();
    }

    // Another version can have other fields, so only its number is read
    public static HelloDTO DeserializeHello(byte[] data)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        HelloDTO dto = new HelloDTO();

        dto.version = reader.ReadInt32();
        if (dto.version == Messages.GameVersion)
            dto.player = DeserializePlayer(reader.ReadBytes(data.Length - sizeof(int)));

        return dto;
    }

    public static byte[] Serialize(WelcomeDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(dto.playerId);
        writer.Write(dto.name);

        return stream.ToArray();
    }

    public static WelcomeDTO DeserializeWelcome(byte[] data)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        WelcomeDTO dto = new WelcomeDTO();

        dto.playerId = reader.ReadInt32();
        dto.name = reader.ReadString();

        return dto;
    }

    public static byte[] Serialize(PingDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(dto.time);
        writer.Write(dto.pingMs);

        return stream.ToArray();
    }

    public static PingDTO DeserializePing(byte[] data)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        PingDTO dto = new PingDTO();

        dto.time = reader.ReadInt32();
        dto.pingMs = reader.ReadInt32();

        return dto;
    }

    public static byte[] Serialize(PongDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(dto.time);
        writer.Write(dto.waited);

        return stream.ToArray();
    }

    public static PongDTO DeserializePong(byte[] data)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        PongDTO dto = new PongDTO();

        dto.time = reader.ReadInt32();
        dto.waited = reader.ReadInt32();

        return dto;
    }
}
