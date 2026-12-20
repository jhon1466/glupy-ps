using SqlSugar;

namespace Bd2.Server.Common.Managers;

// Referencias a personajes que ya no existen (p. ej. personajes temporales de la historia que caducan,
// o borrados desde GM Tools). Si una formación, traje o equipo apunta a un InvenIndex que no está en
// CharInfo, el juego falla al entrar con "Data not found exception (CharDBInfo, id:0) - InvenIndex : N".
// Se limpia al iniciar sesión, antes de que el juego cargue nada.
public static class CharRefFix
{
	private const string Missing = "NOT IN (SELECT InvenIndex FROM CharInfo WHERE Uid = @uid)";

	public static int Clean(ISqlSugarClient db, long uid)
	{
		var p = new SugarParameter("@uid", uid);
		int n = 0;
		n += Exec(db, $"DELETE FROM DeckInfo WHERE Uid = @uid AND CharInvenIndex > 0 AND CharInvenIndex {Missing}", p);
		n += Exec(db, $"UPDATE FieldDeckInfo SET CharInvenIndex = 0, CostumeInvenIndex = 0 WHERE Uid = @uid AND CharInvenIndex > 0 AND CharInvenIndex {Missing}", p);
		n += Exec(db, $"DELETE FROM MonsterHuntDeckInfo WHERE Uid = @uid AND CharInvenIndex > 0 AND CharInvenIndex {Missing}", p);
		n += Exec(db, $"DELETE FROM DeckCostumeSettingInfo WHERE Uid = @uid AND CharInvenIndex > 0 AND CharInvenIndex {Missing}", p);
		n += Exec(db, $"DELETE FROM EquipPresetInfo WHERE Uid = @uid AND CharInvenIndex > 0 AND CharInvenIndex {Missing}", p);
		n += Exec(db, $"DELETE FROM GuildSupporterSlot WHERE Uid = @uid AND CharInvenIndex > 0 AND CharInvenIndex {Missing}", p);
		n += Exec(db, $"UPDATE EquipInfo SET UseChar = 0 WHERE Uid = @uid AND UseChar > 0 AND UseChar {Missing}", p);
		n += Exec(db, $"UPDATE CostumeInfo SET UseChar = NULL WHERE Uid = @uid AND UseChar > 0 AND UseChar {Missing}", p);
		return n;
	}

	private static int Exec(ISqlSugarClient db, string sql, SugarParameter p)
	{
		try { return db.Ado.ExecuteCommand(sql, p); }
		catch { return 0; } // tabla o columna aún no creada en esta base de datos
	}
}
