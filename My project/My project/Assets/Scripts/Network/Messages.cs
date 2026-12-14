using System;
using System.Collections.Generic;
using System.IO;

public enum MsgType : byte
{
    Hello = 1,
    Welcome = 2,
    Refuse = 3,
    Leave = 4,
    Ping = 5,
    Pong = 6,
    Events = 7,       // the ones that cannot be lost, inside a ReliableChannel
    PlayerList = 8,
    Chat = 9,
    GameStart = 10,
    Ready = 11,
    GameOver = 12,
    Replication = 13,
    Input = 14,
    Shot = 15,
    ShotResult = 16,
}

// Every message: one MsgType byte, then the content
public static class Messages
{
    public const int GameVersion = 16;   // one more every time the messages change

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

    // From a client, or from the server when it closes
    public static byte[] Leave()
    {
        return new byte[] { (byte)MsgType.Leave };
    }

    // From a client, only what it wrote. The server adds the name before sending it to everybody
    public static byte[] Chat(string text)
    {
        return WrapText(MsgType.Chat, text);
    }

    public static byte[] Ping(PingDTO dto)
    {
        return Wrap(MsgType.Ping, Serializer.Serialize(dto));
    }

    public static byte[] Pong(PongDTO dto)
    {
        return Wrap(MsgType.Pong, Serializer.Serialize(dto));
    }

    public static byte[] PlayerList(List<PlayerDTO> players)
    {
        return Wrap(MsgType.PlayerList, Serializer.Serialize(players));
    }

    public static byte[] Shot(ShotDTO dto)
    {
        return Wrap(MsgType.Shot, Serializer.Serialize(dto));
    }

    public static byte[] ShotResult(ShotResultDTO dto)
    {
        return Wrap(MsgType.ShotResult, Serializer.Serialize(dto));
    }

    public static byte[] Input(InputDTO dto)
    {
        return Wrap(MsgType.Input, Serializer.Serialize(dto));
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

    // Leaves 'reader' after the type byte. False for an empty message or an unknown type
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

    public static bool ReadPong(BinaryReader reader, out PongDTO dto)
    {
        return Read(reader, Serializer.DeserializePong, out dto);
    }

    public static bool ReadPlayerList(BinaryReader reader, out List<PlayerDTO> players)
    {
        return Read(reader, Serializer.DeserializePlayerList, out players);
    }

    public static bool ReadShot(BinaryReader reader, out ShotDTO dto)
    {
        return Read(reader, Serializer.DeserializeShot, out dto);
    }

    public static bool ReadShotResult(BinaryReader reader, out ShotResultDTO dto)
    {
        return Read(reader, Serializer.DeserializeShotResult, out dto);
    }

    public static bool ReadInput(BinaryReader reader, out InputDTO dto)
    {
        return Read(reader, Serializer.DeserializeInput, out dto);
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
        byte[] message = new byte[1 + content.Length];
        message[0] = (byte)type;
        content.CopyTo(message, 1);
        return message;
    }

    // False if the rest of the message cannot be read by 'deserialize'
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
