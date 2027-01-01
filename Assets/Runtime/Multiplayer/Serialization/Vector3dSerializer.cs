using FishNet.Serializing;

namespace SpaceStuff
{
    public static class Vector3dSerializer
    {
        public static void WriteVector3d(
            this Writer writer,
            Vector3d value)
        {
            writer.WriteDouble(value.x);
            writer.WriteDouble(value.y);
            writer.WriteDouble(value.z);
        }

        public static Vector3d ReadVector3d(
            this Reader reader)
        {
            Vector3d result = new Vector3d
            {
                x = reader.ReadDouble(),
                y = reader.ReadDouble(),
                z = reader.ReadDouble()
            };

            return result;
        }
    }
}
