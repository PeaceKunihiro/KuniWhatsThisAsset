using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;

namespace KuniWhatsThisAsset.Core;

public sealed record CapacityTexture(string Key,string Path,string Uses,int Width,int Height,long? Bytes,string Basis,string Issue);
public sealed record CapacityFile(string Key,string Path,long Bytes);
public sealed record ModelCapacity(long MeshBytes,CapacityTexture[] Textures,CapacityFile[] Files,int UnresolvedReferences,string[] Notes)
{
    public const string Disclaimer="Unityプロジェクトの増加量・VRCバンドル容量・実測VRAMとは異なる参考値です。3項目は合算しません。";
    public long TextureBytes => Textures.Sum(t=>t.Bytes??0);
    public long FileBytes => Files.Sum(f=>f.Bytes);
    public int UnknownTextures => Textures.Count(t=>t.Bytes==null);
    public bool HasTextureEstimate => Textures.Length==0?UnresolvedReferences==0:Textures.Any(t=>t.Bytes!=null);
    public static string Size(long bytes)=>bytes<1024?$"{bytes:N0} B":bytes<1048576?$"{bytes/1024d:N2} KiB":$"{bytes/1048576d:N2} MiB";
    public void Validate()
    {
        static bool Text(string? s,int max=4096)=>s!=null&&s.Length<=max;
        if(MeshBytes<0||MeshBytes>1L<<50||Textures==null||Files==null||Notes==null||Textures.Length>512||Files.Length>2048||Notes.Length>32||UnresolvedReferences is <0 or >100000||Notes.Any(n=>!Text(n)))throw new InvalidDataException("容量目安の件数・値が不正です。");
        if(Textures.Any(t=>t==null||!Text(t.Key,32768)||!Text(t.Path,32768)||!Text(t.Uses)||!Text(t.Basis)||!Text(t.Issue)||t.Width is <0 or >16384||t.Height is <0 or >16384||(t.Width==0)!=(t.Height==0)||t.Bytes is <0 or >1125899906842624L||t.Bytes!=null&&t.Width==0)||Textures.Select(t=>t.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Textures.Length)throw new InvalidDataException("テクスチャ容量の記録が不正です。");
        if(Files.Any(f=>f==null||!Text(f.Key,32768)||!Text(f.Path,32768)||f.Bytes is <0 or >1125899906842624L)||Files.Select(f=>f.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Files.Length)throw new InvalidDataException("依存ファイル容量の記録が不正です。");
    }
    public static long BasicMeshBytes(ModelPreviewData model)
    {
        model.Validate();long total=0;var seen=new HashSet<string>(StringComparer.Ordinal);
        var arrays=new HashSet<float[]>(ReferenceEqualityComparer.Instance);
        foreach(var mesh in model.Meshes)
        {
            if(mesh.SourceMeshKey.Length>0?!seen.Add(mesh.SourceMeshKey):!arrays.Add(mesh.Positions))continue;
            total=checked(total+((long)mesh.Positions.Length+mesh.Normals.Length+(mesh.UV?.Length??0)+mesh.Indices.Length)*4);
        }
        return total;
    }
    public static (int Width,int Height) Dimensions(byte[] b,string path)
    {
        int w=0,h=0;string ext=Path.GetExtension(path).ToLowerInvariant();
        if(b.Length>=24&&b.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})){w=BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(16,4));h=BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(20,4));}
        else if(b.Length>=10&&(b.AsSpan(0,6).SequenceEqual("GIF87a"u8)||b.AsSpan(0,6).SequenceEqual("GIF89a"u8))){w=BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(6,2));h=BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(8,2));}
        else if(ext==".tga"&&b.Length>=18&&b[2] is 2 or 3 or 10 or 11){w=BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(12,2));h=BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(14,2));}
        else if(b.Length>=26&&b[0]=='B'&&b[1]=='M'&&BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(14,4))>=40){w=BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(18,4));int raw=BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(22,4));h=raw==int.MinValue?0:Math.Abs(raw);}
        else if(b.Length>=26&&b.AsSpan(0,4).SequenceEqual("8BPS"u8)){h=BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(14,4));w=BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(18,4));}
        else if(b.Length>4&&b[0]==255&&b[1]==216)
        {
            for(int i=2;i+3<b.Length;)
            {
                if(b[i++]!=255)continue;byte marker=b[i++];if(marker==255){i--;continue;}if(marker is 0xd9 or 0xda)break;if(marker==0xd8||marker is >=0xd0 and <=0xd7)continue;
                int size=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(i,2));if(size<2||size>b.Length-i)break;
                if(marker is 0xc0 or 0xc1 or 0xc2 or 0xc3 or 0xc5 or 0xc6 or 0xc7 or 0xc9 or 0xca or 0xcb or 0xcd or 0xce or 0xcf){if(size<7)break;h=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(i+3,2));w=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(i+5,2));break;}i+=size;
            }
        }
        return w is >0 and <=16384&&h is >0 and <=16384?(w,h):(0,0);
    }
    private static MatchCollection Matches(string text,string pattern)=>Regex.Matches(text,pattern,RegexOptions.Multiline|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1));
    public static (string Slot,UnityReference Reference)[] TextureSlots(string material)
    {
        string section=Matches(material,@"^    m_TexEnvs:[^\r\n]*\r?\n([\s\S]*?)(?=^    (?:m_Ints|m_Floats|m_Colors):|\z)").FirstOrDefault()?.Groups[1].Value??"";
        return Matches(section,@"^[ \t]*- ([^:\r\n]+):[ \t]*\r?\n[ \t]+m_Texture: \{([^}\r\n]+)\}").Select(m=>(m.Groups[1].Value,PrefabAnalysis.ParseReference(m.Groups[2].Value))).Where(p=>p.Item2.FileId!="0").Take(513).ToArray();
    }
    public static CapacityTexture Estimate(string key,string path,string uses,int width,int height,string meta)
    {
        if(width<=0||height<=0||width>16384||height>16384)return new(key,path,uses,0,0,null,"未算出","寸法未取得・未対応形式・入力上限等");
        int? Field(string text,string name){var m=Matches(text,@"^[ \t]+"+Regex.Escape(name)+@": (-?\d+)[ \t]*$").FirstOrDefault();return m!=null&&int.TryParse(m.Groups[1].Value,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)?n:null;}
        var platforms=Matches(meta,@"^  - serializedVersion:[^\r\n]*\r?\n([\s\S]*?)(?=^  - serializedVersion:|^  [A-Za-z]|\z)");
        string platform=platforms.FirstOrDefault(m=>m.Value.Contains("buildTarget: Standalone",StringComparison.Ordinal)&&Field(m.Value,"overridden")==1)?.Value??platforms.FirstOrDefault(m=>m.Value.Contains("buildTarget: DefaultTexturePlatform",StringComparison.Ordinal))?.Value??meta;
        int max=Field(platform,"maxTextureSize")??2048;max=Math.Clamp(max,1,16384);
        int npot=Field(meta,"nPOTScale")??0;
        int Pot(int n)=>npot switch{1=>Nearest(n),2=>(int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)n),3=>1<<System.Numerics.BitOperations.Log2((uint)n),_=>n};
        int w=Pot(width),h=Pot(height);double scale=Math.Min(1,(double)max/Math.Max(w,h));w=Math.Max(1,(int)(w*scale));h=Math.Max(1,(int)(h*scale));
        bool mip=Field(meta,"enableMipMap")!=0;int format=Field(platform,"textureFormat")??-1;string label;int block=0,unit=4;
        switch(format){case 10:label="BC1/DXT1";block=4;unit=8;break;case 12:label="BC3/DXT5";block=4;unit=16;break;case 25:label="BC7";block=4;unit=16;break;case 26:label="BC4";block=4;unit=8;break;case 27:label="BC5";block=4;unit=16;break;case 3:label="RGB24";unit=3;break;case 4:case 5:label="RGBA32/ARGB32";break;case 17:label="RGBAHalf";unit=8;break;case 20:label="RGBAFloat";unit=16;break;default:label="RGBA32仮定（自動・未対応形式）";break;}
        bool shapeUnknown=(Field(meta,"textureShape")??1)!=1;if(shapeUnknown)return new(key,path,uses,width,height,null,"未算出","Cube・配列・3D等は未対応");
        long bytes=MipBytes(w,h,mip,block,unit);
        string basis=$"PC/Standalone想定・{w}×{h}・{label}・"+(mip?"全MipMapあり":"MipMapなし")+(meta.Length==0?"・metaなしの既定仮定":"")+"。CPUコピー・常駐Mip制御は含みません。";
        return new(key,path,uses,width,height,bytes,basis,"");
    }
    private static int Nearest(int n){int lo=1<<System.Numerics.BitOperations.Log2((uint)n);int hi=lo==n?lo:lo*2;return n-lo<hi-n?lo:hi;}
    public static long MipBytes(int w,int h,bool mip,int block,int unit)
    {
        if(w is <1 or >16384||h is <1 or >16384||block<0||unit is <1 or >16)throw new ArgumentOutOfRangeException(nameof(w));
        long total=0;while(true){total+=block==0?(long)w*h*unit:(((long)w+block-1)/block)*(((long)h+block-1)/block)*unit;if(!mip||w==1&&h==1)return total;w=Math.Max(1,w/2);h=Math.Max(1,h/2);}
    }
}
