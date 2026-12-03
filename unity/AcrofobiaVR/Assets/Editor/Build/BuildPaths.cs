namespace Acrofobia.Editor.Build
{
    /// <summary>Asset locations used by the builder. Everything under Generated is safe to delete and rebuild.</summary>
    public static class BuildPaths
    {
        public const string Art = "Assets/Art";
        public const string External = Art + "/External/PolyHaven";
        public const string Generated = Art + "/Generated";
        public const string Materials = Generated + "/Materials";
        public const string Meshes = Generated + "/Meshes";
        public const string Prefabs = Generated + "/Prefabs";
        public const string Textures = Generated + "/Textures";
        public const string Terrain = Generated + "/Terrain";
        public const string Rendering = Generated + "/Rendering";
        public const string Data = "Assets/Data";
        public const string Levels = Data + "/Levels";
        public const string Settings = "Assets/Settings";

        public const string CanyonSky = External + "/Skies/kloofendal_48d_partly_cloudy_puresky_4k.hdr";
        public const string MeadowSky = External + "/Skies/kloppenheim_06_puresky_4k.hdr";

        public static string PolyHavenTexture(string id, string map, string resolution) =>
            $"{External}/{id}/{id}_{map}_{resolution}.jpg";
    }
}
