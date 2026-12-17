using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.DAO.Game;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

// Cocina real: recetas conocidas (RecipeInfo), cocinar e investigar recetas con CookingTable.
public static class CookingLogic
{
	public const int FoodType = 5;

	public static List<D.CookingTable> Recipes() => TableReward.T("CookingTable", D.CookingTable.Parser);

	// El juego regala las recetas de nivel de talento <= GiveRecipeMaxSkillLevel; las demás se descubren investigando.
	public static void GrantStarterRecipes(ISqlSugarClient db, long uid)
	{
		int max = TableReward.T("GameDefaultTable", D.GameDefaultTable.Parser).FirstOrDefault()?.GiveRecipeMaxSkillLevel ?? 0;
		HashSet<int> known = Known(db, uid);
		List<RecipeInfoDao> add = Recipes().Where(r => r.TalentLevel <= max && !known.Contains(r.Id))
			.Select(r => new RecipeInfoDao { Uid = uid, RecipeId = r.Id }).ToList();
		if (add.Count > 0) db.Insertable(add).ExecuteCommand();
	}

	public static HashSet<int> Known(ISqlSugarClient db, long uid)
	{
		return new HashSet<int>(db.Queryable<RecipeInfoDao>().Where(x => x.Uid == uid).Select(x => x.RecipeId).ToList());
	}

	public static void Learn(ISqlSugarClient db, long uid, int recipeId)
	{
		if (!Known(db, uid).Contains(recipeId)) db.Insertable(new RecipeInfoDao { Uid = uid, RecipeId = recipeId }).ExecuteCommand();
	}

	// Experiencia de talento del personaje que cocina, sin pasar del tope de su nivel actual.
	public static int AddTalentExp(ISqlSugarClient db, CharInfoDao ch, int times)
	{
		var cd = CharManager.GetCharData(ch.Id);
		var talent = cd == null ? null : TalentManager.GetTalent(cd.TalentId);
		var skill = talent == null ? null : TalentManager.GetTalentSkill(talent.TalentSkillGroupId, ch.TalentLevel);
		if (skill == null) return 0;
		int cap = 0;
		for (int i = 1; i <= ch.TalentLevel; i++) cap += TalentManager.GetTalentGrowth(talent.GrowthGroupId, i)?.NeedExp ?? 0;
		int before = ch.TalentExp;
		ch.TalentExp = Math.Min(cap, ch.TalentExp + skill.GetExp * Math.Max(1, times));
		db.Updateable(ch).UpdateColumns(x => new { x.TalentExp }).ExecuteCommand();
		return ch.TalentExp - before;
	}

	public static List<(int, int, long)> Materials(D.CookingTable r, int times)
	{
		List<(int, int, long)> list = new List<(int, int, long)>();
		for (int i = 0; i < r.MaterialItemId.Count; i++)
			list.Add((FoodType, r.MaterialItemId[i], (long)(i < r.MaterialItemCount.Count ? r.MaterialItemCount[i] : 1) * times));
		return list;
	}

	// Receta cuyos ingredientes son exactamente los elegidos.
	public static D.CookingTable Match(IEnumerable<int> ids)
	{
		List<int> want = ids.Where(x => x != 0).OrderBy(x => x).ToList();
		return Recipes().FirstOrDefault(r => r.MaterialItemId.OrderBy(x => x).SequenceEqual(want));
	}
}
