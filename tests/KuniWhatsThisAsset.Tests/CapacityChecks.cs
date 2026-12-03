using System.Buffers.Binary;
using KuniWhatsThisAsset.Core;
internal static class CapacityChecks
{
    public static void Run(string output,Action<string,Action> test,Action<bool,string> check)
    {
        test("capacity mip chains, block rounding and platform override estimates",()=>
        {
            check(ModelCapacity.MipBytes(4096,4096,true,0,4)==89478484,"RGBA mip total");check(ModelCapacity.MipBytes(4096,4096,true,4,8)==11184824,"BC1 mip total");check(ModelCapacity.MipBytes(1,1,true,4,16)==16,"Block rounding");
            string meta="TextureImporter:\n  mipmaps:\n    enableMipMap: 0\n  platformSettings:\n  - serializedVersion: 3\n    buildTarget: DefaultTexturePlatform\n    maxTextureSize: 2048\n    textureFormat: -1\n    overridden: 0\n  - serializedVersion: 3\n    buildTarget: Standalone\n    maxTextureSize: 1024\n    textureFormat: 25\n    overridden: 1\n";
            var estimate=ModelCapacity.Estimate("a","a.png","main",2048,2048,meta);check(estimate.Bytes==1048576&&estimate.Basis.Contains("BC7"),"Standalone override ignored");
            var fallback=ModelCapacity.Estimate("a","a.png","main",2048,2048,meta.Replace("overridden: 1","overridden: 0"));check(fallback.Bytes==16777216&&fallback.Basis.Contains("仮定"),"Disabled override applied");
        });
        test("capacity headers and all material texture slots including unknown references",()=>
        {
            byte[] png=new byte[24];new byte[]{137,80,78,71,13,10,26,10}.CopyTo(png,0);BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16),2048);BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20),1024);check(ModelCapacity.Dimensions(png,"a.png")== (2048,1024),"PNG dimensions");BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16),int.MaxValue);check(ModelCapacity.Dimensions(png,"a.png")== (0,0),"Unbounded dimension accepted");check(ModelCapacity.Dimensions([255,216,255,192,0,2],"x.jpg")== (0,0),"Malformed JPEG accepted");
            string guid=new('a',32);string text=$"Material:\n  m_SavedProperties:\n    m_TexEnvs:\n    - _BumpMap:\n        m_Texture: {{fileID: 2800000, guid: {guid}, type: 3}}\n    - _Other:\n        m_Texture: {{fileID: 0}}\n    m_Floats: []\n";var slots=ModelCapacity.TextureSlots(text);check(slots.Length==1&&slots[0].Slot=="_BumpMap", "Slot collection missed non-main texture");
        });
        test("capacity basic mesh deduplication and cache validation with legacy fallback",()=>
        {
            var mesh=new PreviewMesh([0,0,0,1,0,0,0,1,0],[0,0,1,0,0,1,0,0,1],[0,1,2],[1,1,1,1]){SourceMeshKey="shared"};var model=new ModelPreviewData(new(6,2,2,1,0,false),[mesh,mesh with{MaterialName="other"}],[]);check(ModelCapacity.BasicMeshBytes(model)==84,"Shared mesh counted twice");
            var capacity=new ModelCapacity(84,[new("tex","a.png","m",4,4,84,"RGBA32",""),new("missing","unknown","m",0,0,null,"unknown","missing")],[new("file","a.fbx",123)],1,[]);capacity.Validate();check(capacity.TextureBytes==84&&capacity.FileBytes==123&&capacity.UnknownTextures==1,"Unknown treated as known");
            var cache=new RenderCache(Path.Combine(output,"capacity-cache-"+Guid.NewGuid().ToString("N")));string key=new('e',64);var entry=new CachedRender(new(3,1,1,1,0,false),[[1],[2],[3]],[]){Capacity=capacity};check(cache.Write(key,entry,new()),"Cache write");check(cache.Read(key)?.Capacity?.TextureBytes==84,"Capacity cache roundtrip");
            cache.Write(key,entry with{Capacity=null},new());check(cache.Read(key)?.Capacity==null,"Legacy missing capacity became zero");bool rejected=false;try{(capacity with{Textures=[capacity.Textures[0] with{Bytes=-1}]}).Validate();}catch(InvalidDataException){rejected=true;}check(rejected,"Bad cached byte count accepted");
        });
    }
}
