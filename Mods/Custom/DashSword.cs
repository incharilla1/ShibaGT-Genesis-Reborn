using GorillaLocomotion;
using ShibaGTGenesisReborn.Libs;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace ShibaGTGenesisReborn.Mods.Custom
{
    internal class DashSword : MonoBehaviour
    {
        private const string TextureUrl = "https://raw.githubusercontent.com/incharilla1/assets/main/Gradient.png";
        private const string ModelUrl = "https://raw.githubusercontent.com/incharilla1/assets/main/Katana.FBX";
        private const string MaterialUrl = "https://raw.githubusercontent.com/incharilla1/assets/main/Katana.mat";

        private static readonly float[] DashSpeeds = { 12f, 20f, 30f };
        private static DashSword host;
        private static GameObject swordObj;
        private static Mesh swordMesh;
        private static Texture2D swordTex;
        private static bool downloading;
        private static bool ready;
        private static bool isRightHand = true;
        private static Vector3 tipLocalOffset = new Vector3(0f, 0f, 0.85f);
        private static Vector3 lastTipPos;
        private static bool hasLastTip;
        private static float dashCooldown;

        private static string Dir => ModsLib.GenesisDirectory;
        private static string CachedTex => Path.Combine(Dir, "Gradient.png");
        private static string CachedFbx => Path.Combine(Dir, "Katana.FBX");
        private static string CachedMat => Path.Combine(Dir, "Katana.mat");

        public static void Run()
        {
            if (host == null)
            {
                GameObject go = new GameObject("DashSwordHost");
                DontDestroyOnLoad(go);
                host = go.AddComponent<DashSword>();
            }

            if (!ready && !downloading)
            {
                downloading = true;
                host.StartCoroutine(LoadAssets());
            }

            if (!ready || swordObj == null) return;

            GTPlayer player = GTPlayer.Instance;
            if (InputHandler.Instance.RightGrip.WasPressed) isRightHand = true;
            else if (InputHandler.Instance.LeftGrip.WasPressed) isRightHand = false;

            Transform hand = isRightHand ? player.RightHand.controllerTransform : player.LeftHand.controllerTransform;
            if (hand == null) return;

            swordObj.transform.position = hand.position;
            swordObj.transform.rotation = hand.rotation;

            Vector3 tipPos = swordObj.transform.TransformPoint(tipLocalOffset);
            if (hasLastTip && Time.deltaTime > 0.0001f)
            {
                Vector3 swingVel = (tipPos - lastTipPos) / Time.deltaTime;
                if (swingVel.magnitude > 4.5f && Time.time >= dashCooldown)
                {
                    float speed = DashSpeeds[mods.dashStrengthIndex % DashSpeeds.Length];
                    GorillaTagger.Instance.rigidbody.linearVelocity = swingVel.normalized * speed;
                    GorillaTagger.Instance.StartVibration(!isRightHand, 0.35f, 0.08f);
                    dashCooldown = Time.time + 0.45f;
                }
            }
            lastTipPos = tipPos;
            hasLastTip = true;
        }

        public static void Kill()
        {
            if (swordObj != null) Destroy(swordObj);
            swordObj = null;
            hasLastTip = false;
            ready = false;
        }

        private static IEnumerator LoadAssets()
        {
            Directory.CreateDirectory(Dir);

            if (swordTex == null)
            {
                if (File.Exists(CachedTex))
                {
                    byte[] data = File.ReadAllBytes(CachedTex);
                    swordTex = new Texture2D(2, 2);
                    swordTex.LoadImage(data);
                }
                else
                {
                    using UnityWebRequest req = UnityWebRequestTexture.GetTexture(TextureUrl);
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        swordTex = DownloadHandlerTexture.GetContent(req);
                        File.WriteAllBytes(CachedTex, req.downloadHandler.data);
                    }
                }
            }

            if (!File.Exists(CachedMat))
            {
                using UnityWebRequest req = UnityWebRequest.Get(MaterialUrl);
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    File.WriteAllBytes(CachedMat, req.downloadHandler.data);
            }

            if (swordMesh == null)
            {
                byte[] fbxBytes = File.Exists(CachedFbx) ? File.ReadAllBytes(CachedFbx) : null;
                if (fbxBytes == null)
                {
                    using UnityWebRequest req = UnityWebRequest.Get(ModelUrl);
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        fbxBytes = req.downloadHandler.data;
                        File.WriteAllBytes(CachedFbx, fbxBytes);
                    }
                }
                if (fbxBytes != null) swordMesh = ParseBinaryFbx(fbxBytes);
            }

            SpawnSword();
            downloading = false;
            ready = true;
        }

        private static void SpawnSword()
        {
            if (swordObj != null) Destroy(swordObj);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("GorillaTag/UberShader");
            Material mat = new Material(shader);
            if (swordTex != null) mat.mainTexture = swordTex;

            if (swordMesh != null)
            {
                swordObj = new GameObject("DashKatana");
                swordObj.AddComponent<MeshFilter>().mesh = swordMesh;
                swordObj.AddComponent<MeshRenderer>().material = mat;

                Vector3 size = swordMesh.bounds.size;
                float maxDim = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                float scale = maxDim > 0.001f ? 0.9f / maxDim : 1f;
                swordObj.transform.localScale = Vector3.one * scale;
                tipLocalOffset = size.y >= size.z && size.y >= size.x ? new Vector3(0f, maxDim * 0.9f, 0f) : new Vector3(0f, 0f, maxDim * 0.9f);
            }
            else
            {
                swordObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(swordObj.GetComponent<Collider>());
                swordObj.GetComponent<Renderer>().material = mat;
                swordObj.transform.localScale = new Vector3(0.03f, 0.06f, 0.9f);
                tipLocalOffset = new Vector3(0f, 0f, 0.45f);
            }
        }

        private static Mesh ParseBinaryFbx(byte[] data)
        {
            if (data.Length < 27 || Encoding.ASCII.GetString(data, 0, 18) != "Kaydara FBX Binary")
                return null;

            using MemoryStream ms = new MemoryStream(data);
            using BinaryReader br = new BinaryReader(ms);
            br.ReadBytes(23);
            uint version = br.ReadUInt32();
            bool is64 = version >= 7500;

            double[] rawVerts = null;
            int[] rawIdx = null;
            double[] rawUv = null;
            int[] rawUvIdx = null;

            ReadNodes(br, ms.Length, is64, (name, props) =>
            {
                if (name == "Vertices" && props.Count > 0 && props[0] is double[] d) rawVerts = d;
                else if (name == "PolygonVertexIndex" && props.Count > 0 && props[0] is int[] i) rawIdx = i;
                else if (name == "UV" && props.Count > 0 && props[0] is double[] uv) rawUv = uv;
                else if (name == "UVIndex" && props.Count > 0 && props[0] is int[] uvi) rawUvIdx = uvi;
            });

            if (rawVerts == null || rawIdx == null || rawVerts.Length < 9) return null;

            int vCount = rawVerts.Length / 3;
            Vector3[] verts = new Vector3[vCount];
            for (int i = 0; i < vCount; i++)
                verts[i] = new Vector3((float)rawVerts[i * 3], (float)rawVerts[i * 3 + 1], (float)rawVerts[i * 3 + 2]);

            List<int> tris = new List<int>(rawIdx.Length * 2);
            List<int> poly = new List<int>(8);
            foreach (int idx in rawIdx)
            {
                bool end = idx < 0;
                poly.Add(end ? ~idx : idx);
                if (end)
                {
                    for (int k = 1; k + 1 < poly.Count; k++)
                    {
                        tris.Add(poly[0]);
                        tris.Add(poly[k]);
                        tris.Add(poly[k + 1]);
                    }
                    poly.Clear();
                }
            }

            Mesh mesh = new Mesh { vertices = verts, triangles = tris.ToArray() };
            if (rawUv != null && rawUvIdx == null && rawUv.Length / 2 == vCount)
            {
                Vector2[] uvs = new Vector2[vCount];
                for (int i = 0; i < vCount; i++)
                    uvs[i] = new Vector2((float)rawUv[i * 2], (float)rawUv[i * 2 + 1]);
                mesh.uv = uvs;
            }
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void ReadNodes(BinaryReader br, long limit, bool is64, Action<string, List<object>> onNode)
        {
            while (br.BaseStream.Position < limit)
            {
                long endOffset = is64 ? (long)br.ReadUInt64() : br.ReadUInt32();
                long numProps = is64 ? (long)br.ReadUInt64() : br.ReadUInt32();
                long propLen = is64 ? (long)br.ReadUInt64() : br.ReadUInt32();
                byte nameLen = br.ReadByte();
                if (endOffset == 0) break;

                string name = Encoding.ASCII.GetString(br.ReadBytes(nameLen));
                long propsEnd = br.BaseStream.Position + propLen;
                List<object> props = new List<object>((int)numProps);
                for (long p = 0; p < numProps; p++)
                    props.Add(ReadProp(br));

                br.BaseStream.Position = propsEnd;
                onNode(name, props);

                int sentinel = is64 ? 25 : 13;
                if (endOffset - br.BaseStream.Position > sentinel)
                    ReadNodes(br, endOffset - sentinel, is64, onNode);
                br.BaseStream.Position = endOffset;
            }
        }

        private static object ReadProp(BinaryReader br)
        {
            char type = (char)br.ReadByte();
            switch (type)
            {
                case 'Y': return br.ReadInt16();
                case 'C': return br.ReadByte() != 0;
                case 'I': return br.ReadInt32();
                case 'F': return br.ReadSingle();
                case 'D': return br.ReadDouble();
                case 'L': return br.ReadInt64();
                case 'S':
                case 'R': return br.ReadBytes(br.ReadInt32());
                case 'd':
                case 'f':
                case 'i':
                case 'l':
                case 'b':
                    int count = br.ReadInt32();
                    int enc = br.ReadInt32();
                    int compLen = br.ReadInt32();
                    byte[] raw = br.ReadBytes(compLen);
                    if (enc == 1)
                    {
                        using MemoryStream src = new MemoryStream(raw, 2, raw.Length - 2);
                        using DeflateStream ds = new DeflateStream(src, CompressionMode.Decompress);
                        using MemoryStream dst = new MemoryStream();
                        ds.CopyTo(dst);
                        raw = dst.ToArray();
                    }
                    if (type == 'd')
                    {
                        double[] arr = new double[count];
                        Buffer.BlockCopy(raw, 0, arr, 0, Math.Min(raw.Length, count * 8));
                        return arr;
                    }
                    if (type == 'f')
                    {
                        double[] arr = new double[count];
                        for (int j = 0; j < count; j++) arr[j] = BitConverter.ToSingle(raw, j * 4);
                        return arr;
                    }
                    if (type == 'i')
                    {
                        int[] arr = new int[count];
                        Buffer.BlockCopy(raw, 0, arr, 0, Math.Min(raw.Length, count * 4));
                        return arr;
                    }
                    return raw;
                default: return null;
            }
        }
    }
}
