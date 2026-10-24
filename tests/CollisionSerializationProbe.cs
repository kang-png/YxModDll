// Executes the installed game's actual serializers in its exact Mono runtime.
// Does not start Unity, Steam, a lobby, or alter any live player.
using System;
using Multiplayer;
using UnityEngine;

public static class CollisionSerializationProbe
{
    public static void Main()
    {
        Console.WriteLine("ASSEMBLY " + typeof(NetFloat).Assembly.Location);
        foreach (float value in new[] { 10f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            const ushort bits = 20;
            int encoded = NetFloat.Quantize(value, 4000f, bits);
            var stream = NetStream.AllocStream();
            stream.Write(encoded, bits); stream.Seek(0);
            int wire = stream.ReadInt32(bits);
            Console.WriteLine("SCALAR input=" + value + " quantized=" + encoded + " wire=" + wire + " decoded=" + NetFloat.Dequantize(wire, 4000f, bits));
            stream.Release();
        }
        foreach (float value in new[] { float.NaN, float.PositiveInfinity })
        {
            var stream = NetStream.AllocStream();
            var encoded = NetVector3.Quantize(new Vector3(value, value, value), 4000f, 20);
            encoded.Write(stream); stream.Seek(0);
            var decoded = NetVector3.Read(stream, 20).Dequantize(4000f);
            Console.WriteLine("VECTOR input=" + value + " decoded=" + decoded.x + "," + decoded.y + "," + decoded.z);
            stream.Release();
        }
        var qs = NetStream.AllocStream();
        var q = NetQuaternion.Quantize(new Quaternion(float.NaN,float.NaN,float.NaN,float.NaN), 9);
        q.Write(qs); qs.Seek(0);
        var received = NetQuaternion.Read(qs, 9); var rotation = received.Dequantize();
        Console.WriteLine("ROTATION NaN -> sel=" + received.sel + " packed=" + received.x + "," + received.y + "," + received.z + " decoded=" + rotation.x + "," + rotation.y + "," + rotation.z + "," + rotation.w);
        qs.Release();
        Console.WriteLine("DONE serialization only; not a collision or visual reproduction");
    }
}
