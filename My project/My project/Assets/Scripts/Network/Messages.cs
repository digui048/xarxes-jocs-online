using System;
using System.Collections.Generic;
using System.IO;

public enum MsgType : byte
{
    Text = 1,
    Player = 2,
    ClimberState = 3,
    GameStart = 4,
    GameOver = 5,
    Replication = 6,
    Hello = 7,
    Welcome = 8,
    Refuse = 9,
    Ping = 10,
    Pong = 11,
    Ready = 12,
}

// Every packet: one MsgType byte, then the content
public static class Messages
{
    public const int GameVersion = 8;   // one more every time the messages change

    public static byte[] Text(string text)
    {
        return WrapText(MsgType.Text, text);
    }

    public static byte[] Hello(HelloDTO dto)
    {
        return Wrap(MsgType.Hello, Serializer.Serialize(dto));
    }

    public static byte[] Welcome(WelcomeDTO dto)
    {
        return Wrap(MsgType.Welcome, Serializer.Serialize(dto));
    }

    public static byte[] Refuse(string reason)
    {
        return WrapText(MsgType.Refuse, reason);
    }

    public static byte[] Ping(PingDTO dto)
    {
        return Wrap(MsgType.Ping, Serializer.Serialize(dto));
    }

    public static byte[] Pong(PingDTO dto)
    {
        return Wrap(MsgType.Pong, Serializer.Serialize(dto));
    }

    public static byte[] Player(PlayerDTO2 dto)
    {
        return Wrap(MsgType.Player, Serializer.Serialize(dto));
    }

    public static byte[] ClimberState(ClimberStateDTO dto)
    {
        return Wrap(MsgType.ClimberState, Serializer.Serialize(dto));
    }

    public static byte[] GameOver(GameOverDTO dto)
    {
        return Wrap(MsgType.GameOver, Serializer.Serialize(dto));
    }

    public static byte[] Ready(ReadyDTO dto)
    {
        return Wrap(MsgType.Ready, Serializer.Serialize(dto));
    }

    public static byte[] GameStart(GameStartDTO dto)
    {
        return Wrap(MsgType.GameStart, Serializer.Serialize(dto));
    }

    // Leaves 'reader' after the type byte. False for an empty packet or an unknown type
    public static bool Open(byte[] data, out MsgType type, out BinaryReader reader)
    {
        reader = new BinaryReader(new MemoryStream(data));
        type = 0;
        if (data.Length == 0) return false;

        type = (MsgType)reader.ReadByte();
        return Enum.IsDefined(typeof(MsgType), type);
    }

    // null if the bytes are not exactly one string
    public static string ReadText(BinaryReader reader)
    {
        try
        {
            string text = reader.ReadString();
            return reader.BaseStream.Position == reader.BaseStream.Length ? text : null;
        }
        catch (IOException) { return null; }
        catch (FormatException) { return null; }
    }

    public static bool ReadHello(BinaryReader reader, out HelloDTO dto)
    {
        return Read(reader, Serializer.DeserializeHello, out dto);
    }

    public static bool ReadWelcome(BinaryReader reader, out WelcomeDTO dto)
    {
        return Read(reader, Serializer.DeserializeWelcome, out dto);
    }

    public static bool ReadPing(BinaryReader reader, out PingDTO dto)
    {
        return Read(reader, Serializer.DeserializePing, out dto);
    }

    public static bool ReadPlayer(BinaryReader reader, out PlayerDTO2 dto)
    {
        return Read(reader, Serializer.DeserializePlayerDTO2, out dto);
    }

    public static bool ReadClimberState(BinaryReader reader, out ClimberStateDTO dto)
    {
        return Read(reader, Serializer.DeserializeClimberState, out dto);
    }

    public static bool ReadGameOver(BinaryReader reader, out GameOverDTO dto)
    {
        return Read(reader, Serializer.DeserializeGameOver, out dto);
    }

    public static bool ReadReady(BinaryReader reader, out ReadyDTO dto)
    {
        return Read(reader, Serializer.DeserializeReady, out dto);
    }

    public static bool ReadGameStart(BinaryReader reader, out GameStartDTO dto)
    {
        return Read(reader, Serializer.DeserializeGameStart, out dto);
    }

    public static string PokemonNames(PlayerDTO2 dto)
    {
        List<string> names = new List<string>();
        foreach (Pokemon p in dto.ownedPokemons) names.Add(p.name);
        return string.Join(", ", names);
    }

    static byte[] WrapText(MsgType type, string text)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write((byte)type);
        writer.Write(text);

        return stream.ToArray();
    }

    static byte[] Wrap(MsgType type, byte[] content)
    {
        byte[] packet = new byte[1 + content.Length];
        packet[0] = (byte)type;
        content.CopyTo(packet, 1);
        return packet;
    }

    // False if the rest of the packet cannot be read by 'deserialize'
    static bool Read<T>(BinaryReader reader, Func<byte[], T> deserialize, out T dto)
    {
        Stream stream = reader.BaseStream;
        byte[] content = reader.ReadBytes((int)(stream.Length - stream.Position));

        try
        {
            dto = deserialize(content);
            return true;
        }
        catch (IOException) { }
        catch (FormatException) { }

        dto = default(T);
        return false;
    }
}
