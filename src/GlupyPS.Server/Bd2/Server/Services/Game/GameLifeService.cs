using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using Google.Protobuf;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Services.Game;

// Life (2.40.16): mundo y parcelas, colocación de objetos, edificios, recolección (tala, minería, cultivo),
// siembra, habilidades, herramientas, cocina, fabricación, comida, tienda, ciudadanos y ayudantes.
public class GameLifeService : IGameLifeService, IBatchEndpointService
{
	public const int TypeLifeCoin = 64;

	public const int TypeWorldObject = 65;

	public const int TypeLifeItem = 66;

	private const int GatherLogging = 1;

	private const int GatherMining = 2;

	private const int GatherFarming = 3;

	private readonly ISqlSugarClient _db;

	public GameLifeService(ISqlSugarClient db)
	{
		_db = db;
	}

	// ---------- diseño ----------

	private static D.LifeDefaultTable Def => DesignCache.Get("LifeDefaultTable", D.LifeDefaultTable.Parser).First();

	private static List<D.LifeItemTable> Items => DesignCache.Get("LifeItemTable", D.LifeItemTable.Parser);

	private static List<D.LifeObjectGroupTable> Groups => DesignCache.Get("LifeObjectGroupTable", D.LifeObjectGroupTable.Parser);

	private static List<D.LifeGatheringObjectTable> Gathering => DesignCache.Get("LifeGatheringObjectTable", D.LifeGatheringObjectTable.Parser);

	// ---------- utilidades ----------

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private static GameActionResult Error()
	{
		return ResultUtil.CreateErrorResult(-1);
	}

	private static long Now => ResetTimes.NowMs();

	private static int Weighted(IList<int> weights)
	{
		int total = weights.Sum();
		if (total <= 0)
		{
			return 0;
		}
		int roll = Random.Shared.Next(total);
		for (int i = 0; i < weights.Count; i++)
		{
			roll -= weights[i];
			if (roll < 0)
			{
				return i;
			}
		}
		return weights.Count - 1;
	}

	private sealed class Ctx
	{
		public long Uid;

		public LifeStateDao Row;

		public LifeInfoResponse St;
	}

	private Ctx Load(long uid)
	{
		LifeStateDao row = _db.Queryable<LifeStateDao>().First(x => x.Uid == uid);
		bool insert = row == null;
		if (insert)
		{
			row = new LifeStateDao { Uid = uid, NextIndex = 1, NextBattleId = 1, NextArtifactId = 1 };
		}
		LifeInfoResponse st = new LifeInfoResponse();
		if (!string.IsNullOrEmpty(row.State))
		{
			try
			{
				st = LifeInfoResponse.Parser.ParseFrom(Convert.FromBase64String(row.State));
			}
			catch
			{
				st = new LifeInfoResponse();
			}
		}
		if (st.LifeUserInfo == null)
		{
			st.LifeUserInfo = new LifeUserDBInfo();
		}
		if (st.LifeUserInfo.LifeCharLevelInfo == null)
		{
			st.LifeUserInfo.LifeCharLevelInfo = new LifeCharLevelDBInfo { LoggingLevel = 1, MiningLevel = 1, FarmingLevel = 1 };
		}
		if (st.LifeToolInfo.Count == 0)
		{
			foreach (int g in DesignCache.Get("LifeToolTable", D.LifeToolTable.Parser).Select(t => t.GroupId).Distinct())
			{
				st.LifeToolInfo.Add(new LifeToolDBInfo { GroupId = g, Id = 1 });
			}
		}
		// Monedas antiguas guardadas en LifeUserInfo pasan al inventario.
		LifeUserInfoDao old = _db.Queryable<LifeUserInfoDao>().First(x => x.Uid == uid);
		if (old != null && old.LifeCoin > 0)
		{
			InventoryOps.Grant(_db, uid, TypeLifeCoin, 0, old.LifeCoin);
			old.LifeCoin = 0;
			_db.Updateable(old).ExecuteCommand();
		}
		if (old != null && st.LifeUserInfo.LifeWorldId == 0 && old.LifeWorldId > 0)
		{
			st.LifeUserInfo.LifeWorldId = old.LifeWorldId;
		}
		Ctx c = new Ctx { Uid = uid, Row = row, St = st };
		if (insert)
		{
			row.State = Convert.ToBase64String(st.ToByteArray());
			_db.Insertable(row).ExecuteCommand();
		}
		return c;
	}

	private void Save(Ctx c)
	{
		c.St.LifeItemInfo.Clear();
		c.St.LifeFurnishingsInfo.Clear();
		c.Row.State = Convert.ToBase64String(c.St.ToByteArray());
		_db.Updateable(c.Row).ExecuteCommand();
	}

	private int NewIndex(Ctx c)
	{
		return c.Row.NextIndex++;
	}

	private LifeWorldObjectPlaceDBInfo Chunk(Ctx c, int chunkId, bool create)
	{
		LifeWorldObjectPlaceDBInfo ch = c.St.ObjectPlaceInfo.FirstOrDefault(p => p.ChunkId == chunkId);
		if (ch == null && create)
		{
			ch = new LifeWorldObjectPlaceDBInfo { ChunkId = chunkId };
			c.St.ObjectPlaceInfo.Add(ch);
		}
		return ch;
	}

	// Busca un objeto guardado: por índice si lo trae, si no por tipo y posición.
	private static LifeWorldObjectDBInfo Find(LifeWorldObjectPlaceDBInfo ch, LifeWorldObjectDBInfo o)
	{
		if (ch == null || o == null)
		{
			return null;
		}
		if (o.Index != 0)
		{
			LifeWorldObjectDBInfo byIndex = ch.Object.FirstOrDefault(x => x.Index == o.Index);
			if (byIndex != null)
			{
				return byIndex;
			}
		}
		return ch.Object.FirstOrDefault(x => x.ObjectId == o.ObjectId && x.X == o.X && x.Y == o.Y);
	}

	private (LifeWorldObjectPlaceDBInfo ch, LifeWorldObjectDBInfo obj) FindAny(Ctx c, int chunkId, LifeWorldObjectDBInfo o)
	{
		LifeWorldObjectPlaceDBInfo ch = Chunk(c, chunkId, false);
		LifeWorldObjectDBInfo found = Find(ch, o);
		if (found == null && o != null && o.Index != 0)
		{
			foreach (LifeWorldObjectPlaceDBInfo other in c.St.ObjectPlaceInfo)
			{
				found = other.Object.FirstOrDefault(x => x.Index == o.Index);
				if (found != null)
				{
					return (other, found);
				}
			}
		}
		return (ch, found);
	}

	private static D.LifeObjectGroupTable Group(int objectId)
	{
		return Groups.FirstOrDefault(g => g.Id == objectId);
	}

	// Coste de construir/colocar un objeto según su tabla (decoración, fabricación o edificio).
	private static List<(int type, int id, long count)> PlaceCost(int objectId, out long buildSeconds)
	{
		buildSeconds = 0;
		List<(int, int, long)> cost = new List<(int, int, long)>();
		D.LifeDecoObjectTable deco = DesignCache.Get("LifeDecoObjectTable", D.LifeDecoObjectTable.Parser).FirstOrDefault(x => x.Id == objectId);
		if (deco != null)
		{
			for (int i = 0; i < deco.RequireItemType.Count; i++)
			{
				cost.Add((deco.RequireItemType[i], deco.RequireItemId[i], deco.RequireItemCount[i]));
			}
			return cost;
		}
		D.LifeCraftingObjectTable craft = DesignCache.Get("LifeCraftingObjectTable", D.LifeCraftingObjectTable.Parser).FirstOrDefault(x => x.Id == objectId);
		if (craft != null)
		{
			for (int i = 0; i < craft.RequireItemType.Count; i++)
			{
				cost.Add((craft.RequireItemType[i], craft.RequireItemId[i], craft.RequireItemCount[i]));
			}
			return cost;
		}
		D.LifeBuildingObjectTable build = DesignCache.Get("LifeBuildingObjectTable", D.LifeBuildingObjectTable.Parser).FirstOrDefault(x => x.Id == objectId);
		if (build != null)
		{
			for (int i = 0; i < build.RequireItemType.Count; i++)
			{
				cost.Add((build.RequireItemType[i], build.RequireItemId[i], build.RequireItemCount[i]));
			}
			buildSeconds = build.StageBuildTime;
		}
		return cost;
	}

	private static Dictionary<(int type, int id), long> Merge(IEnumerable<(int type, int id, long count)> items)
	{
		Dictionary<(int, int), long> d = new Dictionary<(int, int), long>();
		foreach ((int type, int id, long count) i in items)
		{
			if (i.type != 0 && i.count > 0)
			{
				d[(i.type, i.id)] = d.GetValueOrDefault((i.type, i.id)) + i.count;
			}
		}
		return d;
	}

	private bool CanPay(long uid, Dictionary<(int type, int id), long> cost)
	{
		return cost.All(c => InventoryOps.GetBalance(_db, uid, c.Key.type, c.Key.id) >= c.Value);
	}

	private void Pay(long uid, Dictionary<(int type, int id), long> cost, RewardDBInfoBundle bundle)
	{
		foreach (KeyValuePair<(int type, int id), long> c in cost)
		{
			InventoryOps.SpendResult r = InventoryOps.Spend(_db, uid, c.Key.type, c.Key.id, c.Value);
			bundle?.ItemInfo.AddRange(r.Changed);
		}
	}

	private void Give(Ctx c, int type, int id, int count, RewardDBInfoBundle bundle, List<int> newCollection)
	{
		if (count <= 0)
		{
			return;
		}
		ItemDBInfo got = InventoryOps.Grant(_db, c.Uid, type, id, count);
		bundle.ItemInfo.Add(got);
		bundle.ViewItemInfo.Add(new ItemDBInfo { Type = type, Id = id, Count = count });
		D.LifeCollectionTable col = DesignCache.Get("LifeCollectionTable", D.LifeCollectionTable.Parser).FirstOrDefault(x => x.CollectionItemType == type && x.CollectionItemId == id);
		if (col != null && !c.St.LifeCollectionId.Contains(col.Id))
		{
			c.St.LifeCollectionId.Add(col.Id);
			newCollection?.Add(col.Id);
		}
	}

	private void FillInventory(Ctx c, LifeInfoResponse resp)
	{
		resp.LifeUserInfo.LifeCoin = (int)Math.Min(int.MaxValue, InventoryOps.GetBalance(_db, c.Uid, TypeLifeCoin, 0));
		resp.LifeItemInfo.Clear();
		resp.LifeFurnishingsInfo.Clear();
		foreach (ItemInfoDao it in _db.Queryable<ItemInfoDao>().Where(x => x.Uid == c.Uid && x.Count > 0 && (x.Type == TypeLifeItem || x.Type == TypeWorldObject)).ToList())
		{
			(it.Type == TypeLifeItem ? resp.LifeItemInfo : resp.LifeFurnishingsInfo).Add(InventoryOps.ToDb(it));
		}
	}

	private void ExpireBuffs(Ctx c)
	{
		List<LifeEatFoodDBInfo> alive = c.St.LifeDurationBuffInfo.Where(b => b.EndTime > Now).ToList();
		c.St.LifeDurationBuffInfo.Clear();
		c.St.LifeDurationBuffInfo.AddRange(alive);
	}

	// ---------- información ----------

	[BatchEndpoint(null)]
	public GameActionResult LifeInfo(string data, string uid)
	{
		Ctx c = Load(long.Parse(uid));
		ExpireBuffs(c);
		Save(c);
		LifeInfoResponse resp = c.St.Clone();
		FillInventory(c, resp);
		foreach (LifeHelperGachaDBInfo g in Pending(c))
		{
			resp.HelperGachaInfo.Add(g);
		}
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeUserInfo(string data, string uid)
	{
		Ctx c = Load(long.Parse(uid));
		LifeUserDBInfo user = c.St.LifeUserInfo.Clone();
		user.LifeCoin = (int)Math.Min(int.MaxValue, InventoryOps.GetBalance(_db, c.Uid, TypeLifeCoin, 0));
		LifeUserInfoResponse resp = new LifeUserInfoResponse { LifeUserInfo = user };
		resp.LifeCitizenList.AddRange(c.St.LifeCitizenList);
		resp.HelperInfo.AddRange(c.St.HelperInfo);
		return ResultUtil.CreateResult(resp);
	}

	// ---------- mundo ----------

	[BatchEndpoint(null)]
	public GameActionResult LifeWorldChoice(string data, string uid)
	{
		LifeWorldChoiceRequest req = Parse(data, LifeWorldChoiceRequest.Parser);
		D.LifeWorldTable world = DesignCache.Get("LifeWorldTable", D.LifeWorldTable.Parser).FirstOrDefault(w => w.Id == req.WorldId);
		if (world == null)
		{
			return Error();
		}
		Ctx c = Load(long.Parse(uid));
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (c.St.LifeUserInfo.LifeWorldId != world.Id)
		{
			// Al cambiar de mundo, lo que el jugador colocó vuelve a su inventario.
			foreach (LifeWorldObjectDBInfo o in c.St.ObjectPlaceInfo.SelectMany(p => p.Object))
			{
				D.LifeObjectGroupTable g = Group(o.ObjectId);
				if (g != null && g.IsUserEditable == 1 && !IsDefaultObject(c.St.LifeUserInfo.LifeWorldId, o))
				{
					Give(c, TypeWorldObject, o.ObjectId, 1, bundle, null);
				}
			}
			c.St.ObjectPlaceInfo.Clear();
			c.St.LifeUserInfo.ChunkId.Clear();
			c.St.LifeUserInfo.ChunkId.AddRange(world.DefaultChunkId);
			foreach (D.LifeDefaultObjectGroupTable d in DesignCache.Get("LifeDefaultObjectGroupTable", D.LifeDefaultObjectGroupTable.Parser).Where(x => x.WorldId == world.Id))
			{
				Chunk(c, d.ChunkId, true).Object.Add(new LifeWorldObjectDBInfo { X = d.PositionX, Y = d.PositionY, Rotate = d.Rotation, ObjectId = d.GroupId, Index = NewIndex(c) });
			}
			c.St.LifeUserInfo.LifeWorldId = world.Id;
			foreach (LifeHelperDBInfo h in c.St.HelperInfo)
			{
				h.WorkType = 0;
				h.WorkId = 0;
			}
		}
		Save(c);
		LifeWorldChoiceResponse resp = new LifeWorldChoiceResponse { RewardInfoBundle = bundle, ActionObjectEffectValid = true };
		resp.ChunkId.AddRange(c.St.LifeUserInfo.ChunkId);
		return ResultUtil.CreateResult(resp);
	}

	private static bool IsDefaultObject(int worldId, LifeWorldObjectDBInfo o)
	{
		return DesignCache.Get("LifeDefaultObjectGroupTable", D.LifeDefaultObjectGroupTable.Parser).Any(d => d.WorldId == worldId && d.GroupId == o.ObjectId && d.PositionX == o.X && d.PositionY == o.Y);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeWorldChunkExpand(string data, string uid)
	{
		LifeWorldChunkExpandRequest req = Parse(data, LifeWorldChunkExpandRequest.Parser);
		D.LifeChunkExpandTable row = DesignCache.Get("LifeChunkExpandTable", D.LifeChunkExpandTable.Parser).FirstOrDefault(x => x.Id == req.ChunkId);
		Ctx c = Load(long.Parse(uid));
		if (row == null || c.St.LifeUserInfo.ChunkId.Contains(req.ChunkId))
		{
			return Error();
		}
		List<(int, int, long)> list = new List<(int, int, long)>();
		for (int i = 0; i < row.RequireItemType.Count; i++)
		{
			list.Add((row.RequireItemType[i], row.RequireItemId[i], row.RequireItemCount[i]));
		}
		Dictionary<(int type, int id), long> cost = Merge(list);
		if (!CanPay(c.Uid, cost))
		{
			return Error();
		}
		Pay(c.Uid, cost, null);
		c.St.LifeUserInfo.ChunkId.Add(req.ChunkId);
		Save(c);
		LifeUserDBInfo user = c.St.LifeUserInfo.Clone();
		user.LifeCoin = (int)Math.Min(int.MaxValue, InventoryOps.GetBalance(_db, c.Uid, TypeLifeCoin, 0));
		return ResultUtil.CreateResult(new LifeWorldChunkExpandResponse { LifeUserInfo = user });
	}

	// ---------- objetos del mundo ----------

	[BatchEndpoint(null)]
	public GameActionResult LifeWorldObjectPlaceSave(string data, string uid)
	{
		LifeWorldObjectPlaceSaveRequest req = Parse(data, LifeWorldObjectPlaceSaveRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeWorldObjectPlaceDBInfo place = req.ObjectPlaceInfo;
		if (place == null || !c.St.LifeUserInfo.ChunkId.Contains(place.ChunkId))
		{
			return Error();
		}
		LifeWorldObjectPlaceDBInfo ch = Chunk(c, place.ChunkId, true);
		List<(LifeWorldObjectDBInfo obj, bool fromInventory, long build)> added = new List<(LifeWorldObjectDBInfo, bool, long)>();
		List<(int, int, long)> costs = new List<(int, int, long)>();
		Dictionary<int, int> furnitureUse = new Dictionary<int, int>();
		foreach (LifeWorldObjectDBInfo o in place.Object)
		{
			if (Find(ch, o) != null && o.Index != 0)
			{
				continue;
			}
			D.LifeObjectGroupTable g = Group(o.ObjectId);
			if (g == null)
			{
				return Error();
			}
			int placedCount = c.St.ObjectPlaceInfo.SelectMany(p => p.Object).Count(x => x.ObjectId == o.ObjectId) + added.Count(a => a.obj.ObjectId == o.ObjectId);
			if (g.MaxCount > 0 && placedCount >= g.MaxCount)
			{
				return Error();
			}
			int owned = (int)InventoryOps.GetBalance(_db, c.Uid, TypeWorldObject, o.ObjectId) - furnitureUse.GetValueOrDefault(o.ObjectId);
			long build;
			if (owned > 0)
			{
				furnitureUse[o.ObjectId] = furnitureUse.GetValueOrDefault(o.ObjectId) + 1;
				PlaceCost(o.ObjectId, out build);
				added.Add((o, true, build));
			}
			else
			{
				costs.AddRange(PlaceCost(o.ObjectId, out build));
				added.Add((o, false, build));
			}
		}
		Dictionary<(int type, int id), long> cost = Merge(costs);
		foreach (KeyValuePair<int, int> f in furnitureUse)
		{
			cost[(TypeWorldObject, f.Key)] = cost.GetValueOrDefault((TypeWorldObject, f.Key)) + f.Value;
		}
		if (!CanPay(c.Uid, cost))
		{
			return Error();
		}
		Pay(c.Uid, cost, null);
		foreach ((LifeWorldObjectDBInfo obj, bool fromInventory, long build) a in added)
		{
			LifeWorldObjectDBInfo o = a.obj.Clone();
			o.Index = NewIndex(c);
			if (a.build > 0)
			{
				o.StartTime = Now;
				o.EndTime = Now + a.build * 1000;
			}
			ch.Object.Add(o);
		}
		// Los objetos que ya existían se actualizan (rotación, estado interior).
		foreach (LifeWorldObjectDBInfo o in place.Object.Where(o => o.Index != 0))
		{
			LifeWorldObjectDBInfo stored = Find(ch, o);
			if (stored != null)
			{
				stored.Rotate = o.Rotate;
			}
		}
		Save(c);
		return ResultUtil.CreateResult(new LifeWorldObjectPlaceSaveResponse { ObjectPlaceInfo = ch.Clone(), ActionObjectEffectValid = true });
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeWorldObjectUnplaceSave(string data, string uid)
	{
		LifeWorldObjectUnplaceSaveRequest req = Parse(data, LifeWorldObjectUnplaceSaveRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeWorldObjectPlaceDBInfo place = req.ObjectUnplaceInfo;
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		LifeWorldObjectUnplaceSaveResponse resp = new LifeWorldObjectUnplaceSaveResponse { RewardInfoBundle = bundle, ActionObjectEffectValid = true };
		if (place == null)
		{
			return Error();
		}
		LifeWorldObjectPlaceDBInfo ch = Chunk(c, place.ChunkId, false);
		foreach (LifeWorldObjectDBInfo o in place.Object)
		{
			LifeWorldObjectDBInfo stored = Find(ch, o);
			if (stored == null)
			{
				continue;
			}
			D.LifeObjectGroupTable g = Group(stored.ObjectId);
			if (g != null && g.IsUserEditable != 1)
			{
				return Error();
			}
			ch.Object.Remove(stored);
			Give(c, TypeWorldObject, stored.ObjectId, 1, bundle, null);
			foreach (LifeHelperDBInfo h in c.St.HelperInfo.Where(h => h.WorkId == stored.Index))
			{
				bundle.ItemInfo.AddRange(SettleHelper(c, h).ItemInfo);
				h.WorkType = 0;
				h.WorkId = 0;
				resp.HelperInfo.Add(h);
			}
		}
		Save(c);
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeWorldObjectPositionSave(string data, string uid)
	{
		LifeWorldObjectPositionSaveRequest req = Parse(data, LifeWorldObjectPositionSaveRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		foreach (LifeWorldObjectPositionMoveInfo m in req.MoveInfo)
		{
			if (m.BeforeObjectPlaceInfo == null || m.AfterObjectPlaceInfo == null || !c.St.LifeUserInfo.ChunkId.Contains(m.AfterObjectPlaceInfo.ChunkId))
			{
				continue;
			}
			for (int i = 0; i < m.BeforeObjectPlaceInfo.Object.Count && i < m.AfterObjectPlaceInfo.Object.Count; i++)
			{
				(LifeWorldObjectPlaceDBInfo ch, LifeWorldObjectDBInfo obj) found = FindAny(c, m.BeforeObjectPlaceInfo.ChunkId, m.BeforeObjectPlaceInfo.Object[i]);
				if (found.obj == null)
				{
					continue;
				}
				LifeWorldObjectDBInfo after = m.AfterObjectPlaceInfo.Object[i];
				found.obj.X = after.X;
				found.obj.Y = after.Y;
				found.obj.Rotate = after.Rotate;
				if (found.ch.ChunkId != m.AfterObjectPlaceInfo.ChunkId)
				{
					found.ch.Object.Remove(found.obj);
					Chunk(c, m.AfterObjectPlaceInfo.ChunkId, true).Object.Add(found.obj);
				}
			}
		}
		Save(c);
		return ResultUtil.CreateResult(new LifeWorldObjectPositionSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeWorldObjectPositionDeltaSave(string data, string uid)
	{
		LifeWorldObjectPositionDeltaSaveRequest req = Parse(data, LifeWorldObjectPositionDeltaSaveRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		foreach (LifeWorldObjectPositionDeltaMoveInfo m in req.MoveInfo)
		{
			LifeWorldObjectPlaceDBInfo ch = Chunk(c, m.ChunkId, false);
			LifeWorldObjectDBInfo stored = ch?.Object.FirstOrDefault(x => x.ObjectId == m.ObjectId && x.X == m.X && x.Y == m.Y);
			if (stored != null)
			{
				stored.X = m.X + req.Dx;
				stored.Y = m.Y + req.Dy;
				stored.Rotate = m.Rotate;
			}
		}
		Save(c);
		return ResultUtil.CreateResult(new LifeWorldObjectPositionDeltaSaveResponse());
	}

	// Cambios de estado de objetos (crecimiento, regeneración): se guardan tal como los calcula el juego.
	[BatchEndpoint(null)]
	public GameActionResult LifeWorldObjectStatusSave(string data, string uid)
	{
		LifeWorldObjectStatusSaveRequest req = Parse(data, LifeWorldObjectStatusSaveRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeWorldObjectStatusSaveResponse resp = new LifeWorldObjectStatusSaveResponse();
		foreach (LifeWorldObjectPlaceDBInfo p in req.ObjectPlaceInfo)
		{
			LifeWorldObjectPlaceDBInfo ch = Chunk(c, p.ChunkId, false);
			LifeWorldObjectPlaceDBInfo outCh = new LifeWorldObjectPlaceDBInfo { ChunkId = p.ChunkId };
			foreach (LifeWorldObjectDBInfo o in p.Object)
			{
				LifeWorldObjectDBInfo stored = Find(ch, o);
				if (stored == null)
				{
					continue;
				}
				stored.Status = o.Status;
				stored.StartTime = o.StartTime;
				stored.EndTime = o.EndTime;
				stored.InnerObject.Clear();
				stored.InnerObject.AddRange(o.InnerObject);
				outCh.Object.Add(stored.Clone());
			}
			resp.ObjectPlaceInfo.Add(outCh);
		}
		Save(c);
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeWorldObjectDecoSave(string data, string uid)
	{
		LifeWorldObjectDecoSaveRequest req = Parse(data, LifeWorldObjectDecoSaveRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeWorldObjectPlaceDBInfo p = req.DecoObjectInfo;
		LifeWorldObjectPlaceDBInfo ch = (p == null) ? null : Chunk(c, p.ChunkId, false);
		if (ch != null)
		{
			foreach (LifeWorldObjectDBInfo o in p.Object)
			{
				LifeWorldObjectDBInfo stored = Find(ch, o);
				if (stored != null)
				{
					stored.Status = o.Status;
					stored.Rotate = o.Rotate;
					stored.InnerObject.Clear();
					stored.InnerObject.AddRange(o.InnerObject);
				}
			}
			Save(c);
		}
		return ResultUtil.CreateResult(new LifeWorldObjectPlaceSaveResponse { ObjectPlaceInfo = ch?.Clone() ?? new LifeWorldObjectPlaceDBInfo(), ActionObjectEffectValid = true });
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeWorldObjectBuildCompleted(string data, string uid)
	{
		LifeWorldObjectBuildCompletedRequest req = Parse(data, LifeWorldObjectBuildCompletedRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeWorldObjectPlaceDBInfo p = req.ObjectPlaceInfo;
		LifeWorldObjectPlaceDBInfo ch = (p == null) ? null : Chunk(c, p.ChunkId, false);
		LifeWorldObjectPlaceDBInfo outCh = new LifeWorldObjectPlaceDBInfo { ChunkId = p?.ChunkId ?? 0 };
		foreach (LifeWorldObjectDBInfo o in p?.Object ?? new Google.Protobuf.Collections.RepeatedField<LifeWorldObjectDBInfo>())
		{
			LifeWorldObjectDBInfo stored = Find(ch, o);
			if (stored == null)
			{
				continue;
			}
			// Solo se termina si ya pasó el tiempo de obra (con 5 s de margen).
			if (stored.EndTime > Now + 5000)
			{
				return Error();
			}
			stored.Status = o.Status;
			stored.StartTime = 0;
			stored.EndTime = 0;
			outCh.Object.Add(stored.Clone());
		}
		Save(c);
		return ResultUtil.CreateResult(new LifeWorldObjectBuildCompletedResponse { ObjectPlaceInfo = outCh });
	}

	// ---------- recolección y siembra ----------

	private static int GrowthGroup(int functionType)
	{
		return functionType;
	}

	private static void AddSkillExp(LifeCharLevelDBInfo lv, int functionType, int exp)
	{
		if (exp <= 0)
		{
			return;
		}
		int max = Def.CharMaxLevel;
		List<D.LifeCharGrowthTable> rows = DesignCache.Get("LifeCharGrowthTable", D.LifeCharGrowthTable.Parser).Where(r => r.GroupId == GrowthGroup(functionType)).ToList();
		int level = functionType == GatherLogging ? lv.LoggingLevel : (functionType == GatherMining ? lv.MiningLevel : lv.FarmingLevel);
		int cur = (functionType == GatherLogging ? lv.LoggingExp : (functionType == GatherMining ? lv.MiningExp : lv.FarmingExp)) + exp;
		if (level <= 0)
		{
			level = 1;
		}
		while (level < max)
		{
			int need = rows.FirstOrDefault(r => r.Id == level)?.LevelupExp ?? 0;
			if (need <= 0 || cur < need)
			{
				break;
			}
			cur -= need;
			level++;
		}
		if (level >= max)
		{
			cur = 0;
		}
		switch (functionType)
		{
		case GatherLogging:
			lv.LoggingLevel = level;
			lv.LoggingExp = cur;
			break;
		case GatherMining:
			lv.MiningLevel = level;
			lv.MiningExp = cur;
			break;
		default:
			lv.FarmingLevel = level;
			lv.FarmingExp = cur;
			break;
		}
	}

	// Un "uniqueId" de recompensa es un grupo de objetos; los cultivos tienen calidad 1-3 según la tabla de calidad.
	private static int ItemForUnique(int uniqueId, int cropGradePoolId)
	{
		List<D.LifeItemTable> group = Items.Where(i => i.UniqueId == uniqueId).ToList();
		if (group.Count == 0)
		{
			return 0;
		}
		if (group.Count == 1 || group.All(i => i.Grade == 0))
		{
			return group[0].Id;
		}
		List<D.LifeCropGradeTable> pools = DesignCache.Get("LifeCropGradeTable", D.LifeCropGradeTable.Parser);
		D.LifeCropGradeTable pool = pools.FirstOrDefault(p => p.Id == cropGradePoolId) ?? pools.Where(p => p.Id < 999).OrderBy(p => Math.Abs(p.Id - cropGradePoolId)).FirstOrDefault();
		int grade = (pool == null) ? 1 : pool.Grade[Weighted(pool.Ratio)];
		return (group.FirstOrDefault(i => i.Grade == grade) ?? group.OrderBy(i => i.Grade).First()).Id;
	}

	private static D.LifeGatheringObjectTable GatherRow(int outerGroup, LifeWorldObjectDBInfo inner)
	{
		List<D.LifeGatheringObjectTable> rows = Gathering.Where(g => g.GroupId == outerGroup && g.Id == inner.ObjectId).ToList();
		if (rows.Count == 0)
		{
			rows = Gathering.Where(g => g.Id == inner.ObjectId).ToList();
		}
		// Un cultivo ya maduro (pasó su hora de fin) está en la última etapa, la que da la cosecha.
		if (rows.Count > 0 && rows[0].FunctionType == GatherFarming && inner.EndTime > 0 && inner.EndTime <= ResetTimes.NowMs() + 5000)
		{
			return rows.OrderByDescending(g => g.Stage).First();
		}
		return rows.FirstOrDefault(g => g.Stage == inner.Status) ?? rows.OrderByDescending(g => g.Stage).FirstOrDefault();
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeWorldObjectGathering(string data, string uid)
	{
		LifeWorldObjectGatheringRequest req = Parse(data, LifeWorldObjectGatheringRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeCharLevelDBInfo lv = c.St.LifeUserInfo.LifeCharLevelInfo;
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		List<int> newCollection = new List<int>();
		LifeWorldObjectPlaceDBInfo lastChunk = null;
		foreach (LifeWorldObjectPlaceDBInfo p in req.ObjectPlaceInfo)
		{
			LifeWorldObjectPlaceDBInfo ch = Chunk(c, p.ChunkId, false);
			LifeWorldObjectPlaceDBInfo outCh = new LifeWorldObjectPlaceDBInfo { ChunkId = p.ChunkId };
			foreach (LifeWorldObjectDBInfo o in p.Object)
			{
				LifeWorldObjectDBInfo stored = Find(ch, o);
				if (stored == null)
				{
					continue;
				}
				IEnumerable<LifeWorldObjectDBInfo> targets = (o.InnerObject.Count > 0) ? o.InnerObject : stored.InnerObject.ToList();
				foreach (LifeWorldObjectDBInfo inner in targets.ToList())
				{
					LifeWorldObjectDBInfo storedInner = stored.InnerObject.FirstOrDefault(x => (inner.Index != 0 && x.Index == inner.Index) || (x.ObjectId == inner.ObjectId && x.X == inner.X && x.Y == inner.Y)) ?? inner;
					D.LifeGatheringObjectTable row = GatherRow(stored.ObjectId, storedInner);
					if (row == null || row.RewardItemUniqueId.Count == 0)
					{
						continue;
					}
					// Los cultivos solo se recogen ya maduros.
					if (row.FunctionType == GatherFarming && storedInner.EndTime > Now + 5000)
					{
						continue;
					}
					int gradePool = Math.Max(1, lv.FarmingLevel);
					for (int i = 0; i < row.RewardItemUniqueId.Count; i++)
					{
						for (int n = 0; n < row.RewardItemCount[i]; n++)
						{
							int itemId = ItemForUnique(row.RewardItemUniqueId[i], gradePool);
							if (itemId != 0)
							{
								Give(c, TypeLifeItem, itemId, 1, bundle, newCollection);
							}
						}
					}
					AddSkillExp(lv, row.FunctionType, row.Exp);
					stored.InnerObject.Remove(storedInner);
				}
				outCh.Object.Add(stored.Clone());
			}
			lastChunk = outCh;
		}
		Compact(bundle);
		Save(c);
		LifeWorldObjectGatheringResponse resp = new LifeWorldObjectGatheringResponse
		{
			LifeCharLevelInfo = lv,
			RewardInfoBundle = bundle,
			ObjectPlaceInfo = lastChunk ?? new LifeWorldObjectPlaceDBInfo()
		};
		resp.NewCollectionId.AddRange(newCollection);
		return ResultUtil.CreateResult(resp);
	}

	// Deja en ItemInfo solo el último estado de cada objeto y agrupa lo mostrado.
	private static void Compact(RewardDBInfoBundle bundle)
	{
		List<ItemDBInfo> items = bundle.ItemInfo.GroupBy(i => (i.Type, i.Id, i.InvenIndex)).Select(g => g.Last()).ToList();
		bundle.ItemInfo.Clear();
		bundle.ItemInfo.AddRange(items);
		List<ItemDBInfo> view = bundle.ViewItemInfo.GroupBy(i => (i.Type, i.Id)).Select(g => new ItemDBInfo { Type = g.Key.Type, Id = g.Key.Id, Count = g.Sum(x => x.Count) }).ToList();
		bundle.ViewItemInfo.Clear();
		bundle.ViewItemInfo.AddRange(view);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeSeeding(string data, string uid)
	{
		LifeSeedingRequest req = Parse(data, LifeSeedingRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		List<D.LifeCropSeedTable> seeds = DesignCache.Get("LifeCropSeedTable", D.LifeCropSeedTable.Parser);
		List<(LifeWorldObjectDBInfo stored, LifeWorldObjectDBInfo crop, D.LifeCropSeedTable seed, int chunk)> plan = new List<(LifeWorldObjectDBInfo, LifeWorldObjectDBInfo, D.LifeCropSeedTable, int)>();
		List<(int, int, long)> costs = new List<(int, int, long)>();
		foreach (LifeSeedingInfo s in req.SeedingInfo)
		{
			LifeWorldObjectPlaceDBInfo p = s.ObjectPlaceInfo;
			if (p == null)
			{
				continue;
			}
			LifeWorldObjectPlaceDBInfo ch = Chunk(c, p.ChunkId, false);
			foreach (LifeWorldObjectDBInfo o in p.Object)
			{
				LifeWorldObjectDBInfo stored = Find(ch, o);
				if (stored == null)
				{
					return Error();
				}
				foreach (LifeWorldObjectDBInfo crop in o.InnerObject)
				{
					D.LifeCropSeedTable seed = seeds.FirstOrDefault(x => x.Id == crop.ObjectId);
					if (seed == null || stored.InnerObject.Any(x => x.X == crop.X && x.Y == crop.Y))
					{
						return Error();
					}
					plan.Add((stored, crop, seed, p.ChunkId));
					costs.Add((seed.PriceType, seed.PriceId, seed.PriceCount));
				}
			}
		}
		Dictionary<(int type, int id), long> cost = Merge(costs);
		if (!CanPay(c.Uid, cost))
		{
			return Error();
		}
		Pay(c.Uid, cost, null);
		Dictionary<int, LifeWorldObjectPlaceDBInfo> outChunks = new Dictionary<int, LifeWorldObjectPlaceDBInfo>();
		foreach ((LifeWorldObjectDBInfo stored, LifeWorldObjectDBInfo crop, D.LifeCropSeedTable seed, int chunk) a in plan)
		{
			LifeWorldObjectDBInfo crop = a.crop.Clone();
			crop.Index = NewIndex(c);
			crop.Status = 1;
			crop.StartTime = Now;
			crop.EndTime = Now + a.seed.TotalGrowthTime * 1000L;
			a.stored.InnerObject.Add(crop);
			if (!outChunks.TryGetValue(a.chunk, out var oc))
			{
				oc = new LifeWorldObjectPlaceDBInfo { ChunkId = a.chunk };
				outChunks[a.chunk] = oc;
			}
			if (!oc.Object.Contains(a.stored))
			{
				oc.Object.Add(a.stored);
			}
		}
		Save(c);
		LifeSeedingResponse resp = new LifeSeedingResponse();
		resp.ObjectPlaceInfo.AddRange(outChunks.Values.Select(v => v.Clone()));
		return ResultUtil.CreateResult(resp);
	}

	// Niveles de habilidad que guarda el juego: se aceptan dentro de los límites.
	[BatchEndpoint(null)]
	public GameActionResult LifeStatSave(string data, string uid)
	{
		LifeStatSaveRequest req = Parse(data, LifeStatSaveRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeCharLevelDBInfo lv = req.LifeCharLevelInfo;
		int max = Def.CharMaxLevel;
		if (lv != null && lv.LoggingLevel >= 1 && lv.MiningLevel >= 1 && lv.FarmingLevel >= 1 && lv.LoggingLevel <= max && lv.MiningLevel <= max && lv.FarmingLevel <= max)
		{
			c.St.LifeUserInfo.LifeCharLevelInfo = lv.Clone();
			Save(c);
		}
		return ResultUtil.CreateResult(new LifeStatSaveResponse());
	}

	// ---------- herramientas, cocina, fabricación, comida ----------

	[BatchEndpoint(null)]
	public GameActionResult LifeToolUpgrade(string data, string uid)
	{
		LifeToolUpgradeRequest req = Parse(data, LifeToolUpgradeRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeToolDBInfo tool = c.St.LifeToolInfo.FirstOrDefault(t => t.GroupId == req.GroupId);
		if (tool == null)
		{
			tool = new LifeToolDBInfo { GroupId = req.GroupId, Id = 1 };
			c.St.LifeToolInfo.Add(tool);
		}
		D.LifeToolTable next = DesignCache.Get("LifeToolTable", D.LifeToolTable.Parser).FirstOrDefault(t => t.GroupId == req.GroupId && t.Id == tool.Id + 1);
		if (next == null)
		{
			return Error();
		}
		List<(int, int, long)> list = new List<(int, int, long)>();
		for (int i = 0; i < next.RequireItemType.Count; i++)
		{
			list.Add((next.RequireItemType[i], next.RequireItemId[i], next.RequireItemCount[i]));
		}
		list.Add((TypeLifeCoin, 0, next.UpgradePriceCount));
		Dictionary<(int type, int id), long> cost = Merge(list);
		if (!CanPay(c.Uid, cost))
		{
			return Error();
		}
		Pay(c.Uid, cost, null);
		tool.Id = next.Id;
		Save(c);
		return ResultUtil.CreateResult(new LifeToolUpgradeResponse { GroupId = tool.GroupId, Id = tool.Id });
	}

	// Gasta 'count' objetos de un grupo (uniqueId), empezando por la calidad más baja.
	private List<(int, int, long)> UniqueCost(long uid, int uniqueId, long count, out bool ok)
	{
		List<(int, int, long)> list = new List<(int, int, long)>();
		long left = count;
		foreach (D.LifeItemTable it in Items.Where(i => i.UniqueId == uniqueId).OrderBy(i => i.Grade))
		{
			long have = InventoryOps.GetBalance(_db, uid, TypeLifeItem, it.Id);
			long take = Math.Min(have, left);
			if (take > 0)
			{
				list.Add((TypeLifeItem, it.Id, take));
				left -= take;
			}
			if (left <= 0)
			{
				break;
			}
		}
		ok = left <= 0;
		return list;
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeCooking(string data, string uid)
	{
		LifeCookingRequest req = Parse(data, LifeCookingRequest.Parser);
		D.LifeCookTable row = DesignCache.Get("LifeCookTable", D.LifeCookTable.Parser).FirstOrDefault(x => x.Id == req.Id);
		int count = Math.Max(1, req.Count);
		Ctx c = Load(long.Parse(uid));
		if (row == null)
		{
			return Error();
		}
		List<(int, int, long)> list = new List<(int, int, long)>();
		for (int i = 0; i < row.RequireItemUniqueId.Count; i++)
		{
			list.AddRange(UniqueCost(c.Uid, row.RequireItemUniqueId[i], (long)row.RequireItemCount[i] * count, out var ok));
			if (!ok)
			{
				return Error();
			}
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		Pay(c.Uid, Merge(list), bundle);
		Give(c, TypeLifeItem, row.ResultItemId, count, bundle, null);
		Compact(bundle);
		Save(c);
		return ResultUtil.CreateResult(new LifeCookingResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeCrafting(string data, string uid)
	{
		LifeCraftingRequest req = Parse(data, LifeCraftingRequest.Parser);
		D.LifeCraftingObjectTable row = DesignCache.Get("LifeCraftingObjectTable", D.LifeCraftingObjectTable.Parser).FirstOrDefault(x => x.Id == req.Id);
		int count = Math.Max(1, req.Count);
		Ctx c = Load(long.Parse(uid));
		if (row == null)
		{
			return Error();
		}
		List<(int, int, long)> list = new List<(int, int, long)>();
		for (int i = 0; i < row.RequireItemType.Count; i++)
		{
			list.Add((row.RequireItemType[i], row.RequireItemId[i], (long)row.RequireItemCount[i] * count));
		}
		Dictionary<(int type, int id), long> cost = Merge(list);
		if (!CanPay(c.Uid, cost))
		{
			return Error();
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		Pay(c.Uid, cost, bundle);
		Give(c, TypeWorldObject, row.Id, count, bundle, null);
		Compact(bundle);
		Save(c);
		return ResultUtil.CreateResult(new LifeCraftingResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeEatFood(string data, string uid)
	{
		LifeEatFoodRequest req = Parse(data, LifeEatFoodRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		ExpireBuffs(c);
		LifeEatFoodResponse resp = new LifeEatFoodResponse();
		foreach (ItemDBInfo use in req.UseItem)
		{
			D.LifeItemTable food = Items.FirstOrDefault(i => i.Id == use.Id);
			int n = Math.Max(1, use.Count);
			if (food == null || food.BuffId.Count == 0 || !InventoryOps.Spend(_db, c.Uid, TypeLifeItem, food.Id, n).Ok)
			{
				return Error();
			}
			long seconds = food.BuffId.Select(b => (long)(DesignCache.Get("LifeBuffTable", D.LifeBuffTable.Parser).FirstOrDefault(x => x.Id == b)?.BuffDuration ?? 0)).DefaultIfEmpty(0).Max();
			LifeEatFoodDBInfo buff = c.St.LifeDurationBuffInfo.FirstOrDefault(b => b.ItemId == food.Id);
			long start = Math.Max(Now, buff?.EndTime ?? 0);
			if (buff == null)
			{
				buff = new LifeEatFoodDBInfo { ItemId = food.Id };
				c.St.LifeDurationBuffInfo.Add(buff);
			}
			buff.EndTime = start + seconds * 1000L * n;
			resp.EatFoodInfo.Add(buff.Clone());
		}
		Save(c);
		return ResultUtil.CreateResult(resp);
	}

	// ---------- tienda ----------

	[BatchEndpoint(null)]
	public GameActionResult LifeShopBuyInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		LifeShopBuyInfoResponse resp = new LifeShopBuyInfoResponse
		{
			DailyResetTime = ResetTimes.NextDaily(),
			WeeklyResetTime = ResetTimes.NextWeekly(),
			MonthlyResetTime = ResetTimes.NextMonthly()
		};
		foreach (LifeShopBuyDao b in _db.Queryable<LifeShopBuyDao>().Where(x => x.Uid == self).ToList())
		{
			if (b.ResetTime == 0 || b.ResetTime > Now)
			{
				resp.BuyInfo.Add(new LifeShopBuyDBInfo { GroupId = b.GroupId, Id = b.ShopId, BuyCount = b.BuyCount });
			}
		}
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeShopBuy(string data, string uid)
	{
		LifeShopBuyRequest req = Parse(data, LifeShopBuyRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		D.LifeBuyItemTable row = DesignCache.Get("LifeBuyItemTable", D.LifeBuyItemTable.Parser).FirstOrDefault(x => x.GroupId == req.GroupId && x.Id == req.Id);
		int count = Math.Max(1, req.BuyCount);
		if (row == null)
		{
			return Error();
		}
		LifeShopBuyDao buy = _db.Queryable<LifeShopBuyDao>().First(x => x.Uid == c.Uid && x.GroupId == row.GroupId && x.ShopId == row.Id);
		int already = (buy != null && (buy.ResetTime == 0 || buy.ResetTime > Now)) ? buy.BuyCount : 0;
		if (row.PurchaseLimitType != 0 && row.PurchaseLimitCount > 0 && already + count > row.PurchaseLimitCount)
		{
			return Error();
		}
		InventoryOps.SpendResult spent = InventoryOps.Spend(_db, c.Uid, row.PriceType, row.PriceId, (long)row.PriceCount * count);
		if (!spent.Ok)
		{
			return Error();
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		bundle.ItemInfo.AddRange(spent.Changed);
		Give(c, row.ItemType, row.ItemId, row.ItemCount * count, bundle, null);
		if (buy == null)
		{
			_db.Insertable(new LifeShopBuyDao { Uid = c.Uid, GroupId = row.GroupId, ShopId = row.Id, BuyCount = count, ResetTime = ResetTimes.ForLimitType(row.PurchaseLimitType) }).ExecuteCommand();
		}
		else
		{
			buy.BuyCount = already + count;
			if (already == 0)
			{
				buy.ResetTime = ResetTimes.ForLimitType(row.PurchaseLimitType);
			}
			_db.Updateable(buy).ExecuteCommand();
		}
		Save(c);
		return ResultUtil.CreateResult(new LifeShopBuyResponse { RewardInfo = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeShopSell(string data, string uid)
	{
		LifeShopSellRequest req = Parse(data, LifeShopSellRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		List<D.LifeSellItemTable> table = DesignCache.Get("LifeSellItemTable", D.LifeSellItemTable.Parser);
		List<(int, int, long)> sold = new List<(int, int, long)>();
		List<(int, int, long)> income = new List<(int, int, long)>();
		foreach (SellItemInfo s in req.SellItemInfo)
		{
			D.LifeSellItemTable row = table.FirstOrDefault(x => x.GroupId == s.GroupId && x.Id == s.Id);
			int n = Math.Max(1, s.SellCount);
			if (row == null)
			{
				return Error();
			}
			sold.Add((row.ItemType, row.ItemId, (long)row.ItemCount * n));
			income.Add((row.PriceType, row.PriceId, (long)row.PriceCount * n));
		}
		Dictionary<(int type, int id), long> cost = Merge(sold);
		if (!CanPay(c.Uid, cost))
		{
			return Error();
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		Pay(c.Uid, cost, bundle);
		foreach (KeyValuePair<(int type, int id), long> m in Merge(income))
		{
			Give(c, m.Key.type, m.Key.id, (int)Math.Min(int.MaxValue, m.Value), bundle, null);
		}
		Compact(bundle);
		Save(c);
		return ResultUtil.CreateResult(new LifeShopSellResponse { RewardInfo = bundle });
	}

	// ---------- ciudadanos ----------

	private void PlaceFree(Ctx c, LifeWorldObjectPlaceDBInfo p)
	{
		if (p == null)
		{
			return;
		}
		LifeWorldObjectPlaceDBInfo ch = Chunk(c, p.ChunkId, true);
		foreach (LifeWorldObjectDBInfo o in p.Object)
		{
			LifeWorldObjectDBInfo stored = Find(ch, o);
			if (stored == null)
			{
				LifeWorldObjectDBInfo copy = o.Clone();
				copy.Index = NewIndex(c);
				ch.Object.Add(copy);
			}
			else
			{
				stored.Status = o.Status;
				stored.InnerObject.Clear();
				stored.InnerObject.AddRange(o.InnerObject);
			}
		}
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeCitizenRecruit(string data, string uid)
	{
		LifeCitizenRecruitRequest req = Parse(data, LifeCitizenRecruitRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		if (req.CitizenInfo == null)
		{
			return Error();
		}
		LifeCitizenDBInfo citizen = req.CitizenInfo.Clone();
		citizen.CitizenIndex = c.St.LifeCitizenList.Select(x => x.CitizenIndex).DefaultIfEmpty(0).Max() + 1;
		c.St.LifeCitizenList.Add(citizen);
		PlaceFree(c, req.ObjectPlaceInfo);
		Save(c);
		return ResultUtil.CreateResult(new LifeCitizenRecruitResponse { CitizenInfo = citizen });
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeCitizenAvatarSave(string data, string uid)
	{
		LifeCitizenAvatarSaveRequest req = Parse(data, LifeCitizenAvatarSaveRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeCitizenDBInfo citizen = c.St.LifeCitizenList.FirstOrDefault(x => x.CitizenIndex == req.CitizenInfo?.CitizenIndex);
		if (citizen == null)
		{
			return Error();
		}
		citizen.AvatarInfo = req.CitizenInfo.AvatarInfo?.Clone();
		citizen.CitizenSlotId = req.CitizenInfo.CitizenSlotId;
		PlaceFree(c, req.ObjectPlaceInfo);
		Save(c);
		return ResultUtil.CreateResult(new LifeCitizenAvatarSaveResponse { CitizenInfo = citizen });
	}

	// ---------- ayudantes ----------

	private List<LifeHelperGachaDBInfo> Pending(Ctx c)
	{
		List<LifeHelperGachaDBInfo> list = new List<LifeHelperGachaDBInfo>();
		foreach (string part in (c.Row.Pending ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
		{
			try
			{
				list.Add(LifeHelperGachaDBInfo.Parser.ParseFrom(Convert.FromBase64String(part)));
			}
			catch
			{
			}
		}
		return list;
	}

	private static void SetPending(Ctx c, List<LifeHelperGachaDBInfo> list)
	{
		c.Row.Pending = string.Join(";", list.Select(g => Convert.ToBase64String(g.ToByteArray())));
	}

	private static int SlotOf(LifeWorldObjectPlaceDBInfo p)
	{
		return p?.Object.FirstOrDefault()?.Index ?? 0;
	}

	private static LifeHelperDBInfo RollHelper(int slot, int index)
	{
		List<D.LifeHelperSpeciesTable> species = DesignCache.Get("LifeHelperSpeciesTable", D.LifeHelperSpeciesTable.Parser);
		D.LifeHelperSpeciesTable s = species[Weighted(species.Select(x => x.Ratio).ToList())];
		AvatarUseDBInfo avatar = new AvatarUseDBInfo { UseCharId = s.AvatarCharId, UseBodyAccessoryId = s.HelperBodyaccessoryItemId, UseHairAccessoryId = s.HelperHeadaccessoryItemId };
		if (s.HelperHairItemId.Count > 0)
		{
			avatar.UseHairId = s.HelperHairItemId[Random.Shared.Next(s.HelperHairItemId.Count)];
		}
		if (s.HelperOutfitItemId.Count > 0)
		{
			avatar.UseCostumeId = s.HelperOutfitItemId[Random.Shared.Next(s.HelperOutfitItemId.Count)];
		}
		return new LifeHelperDBInfo { HelperIndex = index, HelperId = s.Id, HelperSlotId = slot, AvatarInfo = avatar };
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeHelperGacha(string data, string uid)
	{
		LifeHelperGachaRequest req = Parse(data, LifeHelperGachaRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		int slot = SlotOf(req.ObjectPlaceInfo);
		List<LifeHelperGachaDBInfo> pending = Pending(c);
		pending.RemoveAll(g => g.HelperSlotId == slot);
		LifeHelperGachaDBInfo gacha = new LifeHelperGachaDBInfo { HelperSlotId = slot };
		for (int i = 0; i < Def.HelperGachaCount; i++)
		{
			gacha.Gacha.Add(RollHelper(slot, i + 1));
		}
		pending.Add(gacha);
		SetPending(c, pending);
		Save(c);
		LifeHelperGachaResponse resp = new LifeHelperGachaResponse();
		resp.HelperInfo.AddRange(gacha.Gacha);
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeHelperGachaDelete(string data, string uid)
	{
		LifeHelperGachaDeleteRequest req = Parse(data, LifeHelperGachaDeleteRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		int slot = SlotOf(req.ObjectPlaceInfo);
		List<LifeHelperGachaDBInfo> pending = Pending(c);
		pending.RemoveAll(g => g.HelperSlotId == slot);
		SetPending(c, pending);
		Save(c);
		return ResultUtil.CreateResult(new LifeHelperGachaDeleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeHelperRecruit(string data, string uid)
	{
		LifeHelperRecruitRequest req = Parse(data, LifeHelperRecruitRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		int slot = req.HelperInfo?.HelperSlotId ?? SlotOf(req.ObjectPlaceInfo);
		List<LifeHelperGachaDBInfo> pending = Pending(c);
		LifeHelperGachaDBInfo gacha = pending.FirstOrDefault(g => g.HelperSlotId == slot) ?? pending.FirstOrDefault(g => g.Gacha.Any(h => h.HelperIndex == req.HelperInfo?.HelperIndex && h.HelperId == req.HelperInfo?.HelperId));
		LifeHelperDBInfo pick = gacha?.Gacha.FirstOrDefault(h => h.HelperIndex == req.HelperInfo?.HelperIndex) ?? gacha?.Gacha.FirstOrDefault(h => h.HelperId == req.HelperInfo?.HelperId);
		if (pick == null)
		{
			return Error();
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		InventoryOps.SpendResult paid = InventoryOps.Spend(_db, c.Uid, TypeLifeCoin, 0, Def.HelperHirePrice);
		if (!paid.Ok)
		{
			return Error();
		}
		bundle.ItemInfo.AddRange(paid.Changed);
		// Cambio (trade): el ayudante que había en ese hueco se va, con lo que haya producido.
		if (req.IsTrade)
		{
			foreach (LifeHelperDBInfo old in c.St.HelperInfo.Where(h => h.HelperSlotId == gacha.HelperSlotId).ToList())
			{
				bundle.ItemInfo.AddRange(SettleHelper(c, old).ItemInfo);
				c.St.HelperInfo.Remove(old);
			}
		}
		LifeHelperDBInfo helper = pick.Clone();
		helper.HelperIndex = c.St.HelperInfo.Select(h => h.HelperIndex).DefaultIfEmpty(0).Max() + 1;
		helper.HelperSlotId = gacha.HelperSlotId;
		helper.HelperName = string.IsNullOrEmpty(req.HelperInfo?.HelperName) ? helper.HelperName : req.HelperInfo.HelperName;
		helper.AssignDate = Now;
		c.St.HelperInfo.Add(helper);
		pending.Remove(gacha);
		SetPending(c, pending);
		PlaceFree(c, req.ObjectPlaceInfo);
		Save(c);
		LifeHelperRecruitResponse resp = new LifeHelperRecruitResponse { RewardBundle = bundle };
		resp.HelperInfo.AddRange(c.St.HelperInfo);
		return ResultUtil.CreateResult(resp);
	}

	private LifeHelperDBInfo Helper(Ctx c, LifeHelperDBInfo h)
	{
		return (h == null) ? null : c.St.HelperInfo.FirstOrDefault(x => x.HelperIndex == h.HelperIndex);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeHelperFire(string data, string uid)
	{
		LifeHelperFireRequest req = Parse(data, LifeHelperFireRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeHelperDBInfo h = Helper(c, req.HelperInfo);
		if (h == null)
		{
			return Error();
		}
		RewardDBInfoBundle bundle = SettleHelper(c, h);
		c.St.HelperInfo.Remove(h);
		PlaceFree(c, req.ObjectPlaceInfo);
		Save(c);
		LifeHelperFireResponse resp = new LifeHelperFireResponse { RewardBundle = bundle };
		resp.HelperInfo.AddRange(c.St.HelperInfo);
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeHelperReName(string data, string uid)
	{
		LifeHelperReNameRequest req = Parse(data, LifeHelperReNameRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeHelperDBInfo h = Helper(c, req.HelperInfo);
		string name = (req.HelperInfo?.HelperName ?? "").Trim();
		if (h == null || name.Length == 0 || name.Length > 24)
		{
			return Error();
		}
		h.HelperName = name;
		Save(c);
		return ResultUtil.CreateResult(new LifeHelperReNameResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeHelperAssign(string data, string uid)
	{
		LifeHelperAssignRequest req = Parse(data, LifeHelperAssignRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeHelperDBInfo h = Helper(c, req.HelperInfo);
		if (h == null)
		{
			return Error();
		}
		RewardDBInfoBundle bundle = SettleHelper(c, h);
		h.WorkType = req.HelperInfo.WorkType;
		h.WorkId = req.HelperInfo.WorkId;
		h.AssignDate = Now;
		PlaceFree(c, req.ObjectPlaceInfo);
		Save(c);
		LifeHelperAssignResponse resp = new LifeHelperAssignResponse { RewardBundle = bundle };
		resp.HelperInfo.AddRange(c.St.HelperInfo);
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeHelperReconnect(string data, string uid)
	{
		LifeHelperReconnectRequest req = Parse(data, LifeHelperReconnectRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeHelperDBInfo h = Helper(c, req.HelperInfo);
		if (h == null)
		{
			return Error();
		}
		h.WorkType = req.HelperInfo.WorkType;
		h.WorkId = req.HelperInfo.WorkId;
		h.HelperSlotId = req.HelperInfo.HelperSlotId != 0 ? req.HelperInfo.HelperSlotId : h.HelperSlotId;
		PlaceFree(c, req.ObjectPlaceInfo);
		Save(c);
		return ResultUtil.CreateResult(new LifeHelperReconnectResponse());
	}

	// Lo que ha producido un ayudante desde su última recogida (ciclos de helperWorkBaseTime, hasta maxRewardTime).
	private List<(int type, int id, int count)> HelperProduce(Ctx c, LifeHelperDBInfo h, bool roll)
	{
		List<(int, int, int)> list = new List<(int, int, int)>();
		if (h.WorkType == 0 || h.AssignDate <= 0)
		{
			return list;
		}
		D.LifeDefaultTable def = Def;
		long elapsed = Math.Min(Now - h.AssignDate, def.MaxRewardTime * 1000L);
		D.LifeCropSeedTable seed = (h.WorkType == GatherFarming) ? DesignCache.Get("LifeCropSeedTable", D.LifeCropSeedTable.Parser).FirstOrDefault(s => s.Id == h.WorkId) : null;
		long cycle = (seed != null ? Math.Max(1, seed.HelperTotalGrowthTime) : Math.Max(1, def.HelperWorkBaseTime)) * 1000L;
		int cycles = (int)(elapsed / cycle);
		if (cycles <= 0)
		{
			return list;
		}
		D.LifeGatheringObjectTable row = Gathering.Where(g => g.FunctionType == h.WorkType && g.Id == h.WorkId).OrderByDescending(g => g.Stage).FirstOrDefault();
		if (row == null)
		{
			return list;
		}
		for (int k = 0; k < cycles; k++)
		{
			for (int i = 0; i < row.RewardItemUniqueId.Count; i++)
			{
				for (int n = 0; n < row.RewardItemCount[i]; n++)
				{
					int itemId = roll ? ItemForUnique(row.RewardItemUniqueId[i], def.HelperCropGradeId) : (Items.Where(x => x.UniqueId == row.RewardItemUniqueId[i]).OrderBy(x => x.Grade).FirstOrDefault()?.Id ?? 0);
					if (itemId != 0)
					{
						list.Add((TypeLifeItem, itemId, 1));
					}
				}
			}
		}
		return list.GroupBy(x => (x.Item1, x.Item2)).Select(g => (g.Key.Item1, g.Key.Item2, g.Sum(x => x.Item3))).ToList();
	}

	private RewardDBInfoBundle SettleHelper(Ctx c, LifeHelperDBInfo h)
	{
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		List<(int type, int id, int count)> produce = HelperProduce(c, h, roll: true);
		if (produce.Count > 0)
		{
			long cycleStart = h.AssignDate;
			foreach ((int type, int id, int count) p in produce)
			{
				Give(c, p.type, p.id, p.count, bundle, null);
			}
			h.AssignDate = Now;
		}
		Compact(bundle);
		return bundle;
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeHelperRewardInfo(string data, string uid)
	{
		Ctx c = Load(long.Parse(uid));
		RewardDBInfoBundle preview = new RewardDBInfoBundle();
		long oldest = 0;
		foreach (LifeHelperDBInfo h in c.St.HelperInfo)
		{
			foreach ((int type, int id, int count) p in HelperProduce(c, h, roll: false))
			{
				preview.ViewItemInfo.Add(new ItemDBInfo { Type = p.type, Id = p.id, Count = p.count });
			}
			if (h.WorkType != 0 && (oldest == 0 || h.AssignDate < oldest))
			{
				oldest = h.AssignDate;
			}
		}
		Compact(preview);
		return ResultUtil.CreateResult(new LifeHelperRewardInfoResponse { AssignTime = oldest, RewardBundle = preview });
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeHelperReward(string data, string uid)
	{
		Ctx c = Load(long.Parse(uid));
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		foreach (LifeHelperDBInfo h in c.St.HelperInfo)
		{
			RewardDBInfoBundle b = SettleHelper(c, h);
			bundle.ItemInfo.AddRange(b.ItemInfo);
			bundle.ViewItemInfo.AddRange(b.ViewItemInfo);
		}
		Compact(bundle);
		Save(c);
		LifeHelperRewardResponse resp = new LifeHelperRewardResponse { RewardBundle = bundle };
		resp.HelperInfo.AddRange(c.St.HelperInfo);
		return ResultUtil.CreateResult(resp);
	}

	// ---------- trucos de desarrollo del cliente ----------

	[BatchEndpoint(null)]
	public GameActionResult LifeCheatBuildComplete(string data, string uid)
	{
		Ctx c = Load(long.Parse(uid));
		foreach (LifeWorldObjectDBInfo o in c.St.ObjectPlaceInfo.SelectMany(p => p.Object).Where(o => o.EndTime > Now))
		{
			o.EndTime = Now;
		}
		Save(c);
		return ResultUtil.CreateResult(new LifeCheatBuildCompleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeCheatGrowth(string data, string uid)
	{
		Ctx c = Load(long.Parse(uid));
		foreach (LifeWorldObjectDBInfo o in c.St.ObjectPlaceInfo.SelectMany(p => p.Object).SelectMany(o => o.InnerObject).Where(o => o.EndTime > Now))
		{
			o.EndTime = Now;
		}
		Save(c);
		return ResultUtil.CreateResult(new LifeCheatGrowthResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeCheatRegen(string data, string uid)
	{
		return ResultUtil.CreateResult(new LifeCheatRegenResponse());
	}

	public long LifeCoin(long uid)
	{
		return InventoryOps.GetBalance(_db, uid, TypeLifeCoin, 0);
	}
}
