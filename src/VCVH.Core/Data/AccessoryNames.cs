using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace VCVH.Core.Data;

public static class AccessoryNames
{
    public static string ItemKey(string id)
    {
        uint crc=0xffffffff;
        foreach(byte b in Encoding.UTF8.GetBytes("ID"+id))
        {
            crc^=b;
            for(int i=0;i<8;i++) crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0u);
        }
        return (~crc).ToString("x8");
    }

    // The local name resource is a MessagePack map, optionally wrapped in YDLZ/zlib.
    // Bound allocation and nesting; unknown non-string metadata is ignored.
    public static Dictionary<string,string> Decode(byte[] bytes)
    {
        const int max=32*1024*1024;
        if(bytes.Length>max) throw new InvalidDataException("Name table too large.");
        if(bytes.AsSpan().StartsWith("YDLZ"u8))
        {
            if(bytes.Length<9)throw new InvalidDataException("Incomplete name table.");
            using var source=new MemoryStream(bytes,8,bytes.Length-8);
            using var z=new ZLibStream(source,CompressionMode.Decompress);
            using var output=new MemoryStream();
            byte[] buffer=new byte[16384];
            int n;
            while((n=z.Read(buffer,0,buffer.Length))>0)
            {
                if(output.Length+n>max)throw new InvalidDataException("Name table exceeds limit.");
                output.Write(buffer,0,n);
            }
            bytes=output.ToArray();
        }
        var reader=new Reader(bytes);
        int count=reader.MapCount();
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<count;i++)
        {
            string key=reader.ReadString();
            if(reader.IsString)
            {
                string value=reader.ReadString();
                if(key.Length==8 && key.All(Uri.IsHexDigit) && !string.IsNullOrWhiteSpace(value))
                    result[key]=value;
            }
            else reader.Skip(0);
        }
        if(!reader.End)throw new InvalidDataException("Unexpected trailing name data.");
        return result;
    }

    private sealed class Reader(byte[] bytes)
    {
        private int _pos;
        public bool End=>_pos==bytes.Length;
        private byte Peek=>_pos<bytes.Length?bytes[_pos]:throw new EndOfStreamException();
        public bool IsString=>(Peek&0xe0)==0xa0 || Peek is 0xd9 or 0xda or 0xdb;
        private byte Byte(){var b=Peek;_pos++;return b;}
        private ReadOnlySpan<byte> Take(int n)
        {
            if(n<0||n>bytes.Length-_pos)throw new EndOfStreamException();
            var s=bytes.AsSpan(_pos,n);_pos+=n;return s;
        }
        private int U16()=>BinaryPrimitives.ReadUInt16BigEndian(Take(2));
        private int U32()=>checked((int)BinaryPrimitives.ReadUInt32BigEndian(Take(4)));
        private static int Count(int n)=>n<=500_000?n:throw new InvalidDataException("Name table item limit.");
        public int MapCount()
        {
            var t=Byte();
            return Count((t&0xf0)==0x80?t&15:t switch{0xde=>U16(),0xdf=>U32(),_=>throw new InvalidDataException("Expected name map.")});
        }
        public string ReadString()
        {
            var t=Byte();
            int n=(t&0xe0)==0xa0?t&31:t switch{0xd9=>Byte(),0xda=>U16(),0xdb=>U32(),_=>throw new InvalidDataException("Expected string.")};
            return new UTF8Encoding(false,true).GetString(Take(n));
        }
        public void Skip(int depth)
        {
            if(depth>24)throw new InvalidDataException("Name metadata nesting limit.");
            byte t=Peek;
            if(IsString){ReadString();return;}
            if((t&0xf0)==0x80||t is 0xde or 0xdf)
            {int n=MapCount();for(int i=0;i<n;i++){Skip(depth+1);Skip(depth+1);}return;}
            Byte();
            if((t&0xf0)==0x90||t is 0xdc or 0xdd)
            {int n=Count((t&0xf0)==0x90?t&15:t==0xdc?U16():U32());for(int i=0;i<n;i++)Skip(depth+1);return;}
            if(t<=0x7f||t>=0xe0||t is 0xc0 or 0xc2 or 0xc3)return;
            int length=t switch
            {
                0xc4=>Byte(),0xc5=>U16(),0xc6=>U32(),
                0xc7=>checked(Byte()+1),0xc8=>checked(U16()+1),0xc9=>checked(U32()+1),
                0xca or 0xce or 0xd2=>4,0xcb or 0xcf or 0xd3=>8,
                0xcc or 0xd0=>1,0xcd or 0xd1=>2,
                0xd4=>2,0xd5=>3,0xd6=>5,0xd7=>9,0xd8=>17,
                _=>throw new InvalidDataException("Unsupported name metadata.")
            };
            Take(length);
        }
    }
}
