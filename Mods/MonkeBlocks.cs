using GorillaTagScripts;
using Photon.Pun;
using ShibaGTGenesisReborn.Libs;
using System.Collections.Generic;
using UnityEngine;

namespace ShibaGTGenesisReborn.Mods
{
    public partial class mods
    {
        private static readonly List<BuilderPiece> blockBuf = new List<BuilderPiece>();
        private static float blockTime;
        private static int orbitIndex;

        private static BuilderTable GetBlocksTable() =>
            BuilderTable.TryGetBuilderTableForZone(GTZone.monkeBlocks, out BuilderTable table) &&
            table.GetTableState() == BuilderTable.TableState.Ready && table.isTableMutable ? table : null;

        private static bool IsFreeBlock(BuilderPiece p) =>
            p != null && !p.isBuiltIntoTable && !p.IsPrivatePlot() &&
            (p.state == BuilderPiece.State.AttachedAndPlaced || p.state == BuilderPiece.State.Dropped || p.state == BuilderPiece.State.AttachedToDropped);

        private static void FillFreeBlocks(BuilderTable table)
        {
            blockBuf.Clear();
            foreach (BuilderPiece p in table.pieces)
                if (IsFreeBlock(p)) blockBuf.Add(p);
        }

        private static bool BlockTick(out BuilderTable table)
        {
            table = Time.time > blockTime ? GetBlocksTable() : null;
            if (table == null) return false;
            blockTime = Time.time + 0.1f;
            return true;
        }

        private static void DropBlock(BuilderTable table, BuilderPiece piece, Vector3 position, Vector3 velocity)
        {
            PhotonView view = table.builderNetworking.photonView;
            if (piece.state != BuilderPiece.State.Dropped)
            {
                view.RPC("PieceGrabbedRPC", RpcTarget.All, table.builderNetworking.CreateLocalCommandId(), piece.pieceId, false,
                    BitPackUtils.PackHandPosRotForNetwork(Vector3.zero, Quaternion.identity), PhotonNetwork.LocalPlayer);
            }
            if (velocity.sqrMagnitude > BuilderTable.MAX_DROP_VELOCITY * BuilderTable.MAX_DROP_VELOCITY)
                velocity = velocity.normalized * BuilderTable.MAX_DROP_VELOCITY;
            view.RPC("PieceDroppedRPC", RpcTarget.All, table.builderNetworking.CreateLocalCommandId(), piece.pieceId,
                position, Random.rotation, velocity, Random.insideUnitSphere * 5f, PhotonNetwork.LocalPlayer);
        }

        private static BuilderPiece PickRandom(BuilderTable table)
        {
            FillFreeBlocks(table);
            return blockBuf.Count > 0 ? blockBuf[Random.Range(0, blockBuf.Count)] : null;
        }

        public static void BlockGun()
        {
            GunLib.StartGun(() =>
            {
                if (!BlockTick(out BuilderTable table)) return;
                BuilderPiece piece = PickRandom(table);
                if (piece == null) return;

                Vector3 hand = GorillaTagger.Instance.rightHandTransform.position;
                DropBlock(table, piece, hand, (GunLib.spherepointer.transform.position - hand).normalized * BuilderTable.MAX_DROP_VELOCITY);
            }, false);
        }

        public static void BlockRain()
        {
            if (!BlockTick(out BuilderTable table)) return;
            BuilderPiece piece = PickRandom(table);
            if (piece == null) return;

            Vector2 offset = Random.insideUnitCircle * 8f;
            DropBlock(table, piece, GorillaTagger.Instance.bodyCollider.transform.position + new Vector3(offset.x, 10f, offset.y), Vector3.down * 5f);
        }

        public static void BringAllBlocks()
        {
            if (!BlockTick(out BuilderTable table)) return;
            Vector3 center = GorillaTagger.Instance.bodyCollider.transform.position;
            int moved = 0;
            foreach (BuilderPiece piece in table.pieces)
            {
                if (!IsFreeBlock(piece) || (piece.transform.position - center).sqrMagnitude <= 9f) continue;
                DropBlock(table, piece, center + Random.insideUnitSphere * 1.5f + Vector3.up, Vector3.zero);
                if (++moved >= 3) break;
            }
        }

        public static void BlockTornado()
        {
            if (!BlockTick(out BuilderTable table)) return;
            FillFreeBlocks(table);
            Vector3 center = GorillaTagger.Instance.bodyCollider.transform.position;
            int count = Mathf.Min(3, blockBuf.Count);
            for (int i = 0; i < count; i++)
            {
                BuilderPiece piece = blockBuf[Random.Range(0, blockBuf.Count)];
                float angle = Random.value * Mathf.PI * 2f, height = Random.Range(0f, 6f), radius = 1f + height * 0.5f;
                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                DropBlock(table, piece, center + outward * radius + Vector3.up * height, Vector3.Cross(Vector3.up, outward) * 8f + Vector3.up * 4f);
            }
        }

        public static void BlockOrbit()
        {
            if (!BlockTick(out BuilderTable table)) return;
            FillFreeBlocks(table);
            if (blockBuf.Count == 0) return;

            Vector3 center = GorillaTagger.Instance.bodyCollider.transform.position;
            blockBuf.Sort((a, b) => (a.transform.position - center).sqrMagnitude.CompareTo((b.transform.position - center).sqrMagnitude));
            int count = Mathf.Min(12, blockBuf.Count);
            for (int k = 0; k < 3; k++)
            {
                int i = orbitIndex++ % count;
                float angle = Time.time * 2f + i * Mathf.PI * 2f / count;
                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                DropBlock(table, blockBuf[i], center + outward * 1.5f + Vector3.up * 0.5f, Vector3.Cross(Vector3.up, outward) * 3f + Vector3.up * 0.25f);
            }
        }

        public static void BlockFountain()
        {
            if (!BlockTick(out BuilderTable table)) return;
            FillFreeBlocks(table);
            if (blockBuf.Count == 0) return;
            Vector3 hand = GorillaTagger.Instance.rightHandTransform.position;
            int count = Mathf.Min(2, blockBuf.Count);
            for (int i = 0; i < count; i++)
                DropBlock(table, blockBuf[Random.Range(0, blockBuf.Count)], hand + Vector3.up * 0.3f, (Vector3.up * 3f + Random.insideUnitSphere).normalized * BuilderTable.MAX_DROP_VELOCITY);
        }

        public static void BlockExplosionGun()
        {
            GunLib.StartGun(() =>
            {
                if (!BlockTick(out BuilderTable table)) return;
                FillFreeBlocks(table);
                if (blockBuf.Count == 0) return;
                Vector3 point = GunLib.spherepointer.transform.position;
                int count = Mathf.Min(3, blockBuf.Count);
                for (int i = 0; i < count; i++)
                {
                    Vector3 direction = (Random.onUnitSphere + Vector3.up).normalized;
                    DropBlock(table, blockBuf[Random.Range(0, blockBuf.Count)], point + direction * 0.3f, direction * BuilderTable.MAX_DROP_VELOCITY);
                }
            }, false);
        }

        public static void DeleteBlockGun()
        {
            GunLib.StartGun(() =>
            {
                if (!BlockTick(out BuilderTable table)) return;
                Vector3 point = GunLib.spherepointer.transform.position;
                BuilderPiece closest = null;
                float bestSqr = 1f;
                foreach (BuilderPiece p in table.pieces)
                {
                    if (!IsFreeBlock(p)) continue;
                    float sqr = (p.transform.position - point).sqrMagnitude;
                    if (sqr < bestSqr) { bestSqr = sqr; closest = p; }
                }
                if (closest != null) table.RequestRecyclePiece(closest, true, -1);
            }, false);
        }

        public static void DeleteAllBlocks()
        {
            if (!BlockTick(out BuilderTable table)) return;
            int deleted = 0;
            foreach (BuilderPiece piece in table.pieces)
            {
                if (!IsFreeBlock(piece)) continue;
                table.RequestRecyclePiece(piece, true, -1);
                if (++deleted >= 3) break;
            }
        }
    }
}
