using System;
using System.Numerics;
using GameHelper;
using GameHelper.RemoteObjects.Components;
using GameHelper.RemoteObjects.States;
using GameHelper.RemoteObjects.States.InGameStateObjects;

namespace NearestEnemyHighlight;

public static class LineOfSightChecker
{
	public static bool HasLineOfSight(Entity playerEntity, Entity targetEntity, float tolerance)
	{
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			InGameState inGameStateObject = Core.States.InGameStateObject;
			AreaInstance val = ((inGameStateObject != null) ? inGameStateObject.CurrentAreaInstance : null);
			if (val == null)
			{
				return true;
			}
			Render val2 = default;
			Render val3 = default;
			if (!playerEntity.TryGetComponent<Render>(out val2, true) || !targetEntity.TryGetComponent<Render>(out val3, true))
			{
				return true;
			}
			Vector2 vector = new Vector2(val2.WorldPosition.X, val2.WorldPosition.Y);
			Vector2 vector2 = new Vector2(val3.WorldPosition.X, val3.WorldPosition.Y);
			float worldToGridConvertor = val.WorldToGridConvertor;
			Vector2 start = new Vector2(vector.X / worldToGridConvertor, vector.Y / worldToGridConvertor);
			Vector2 end = new Vector2(vector2.X / worldToGridConvertor, vector2.Y / worldToGridConvertor);
			return HasLineOfSightGrid(start, end, val.GridWalkableData, val.TerrainMetadata.BytesPerRow, tolerance);
		}
		catch (Exception ex)
		{
			Console.WriteLine("Error checking line of sight: " + ex.Message);
			return true;
		}
	}

	public static bool HasLineOfSight(Entity playerEntity, Entity targetEntity, float tolerance, out LineOfSightDebugInfo debugInfo)
	{
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0089: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f3: Unknown result type (might be due to invalid IL or missing references)
		debugInfo = new LineOfSightDebugInfo
		{
			ToleranceUsed = tolerance
		};
		try
		{
			InGameState inGameStateObject = Core.States.InGameStateObject;
			AreaInstance val = ((inGameStateObject != null) ? inGameStateObject.CurrentAreaInstance : null);
			if (val == null)
			{
				debugInfo.HasLineOfSight = true;
				return true;
			}
			Render val2 = default;
			Render val3 = default;
			if (!playerEntity.TryGetComponent<Render>(out val2, true) || !targetEntity.TryGetComponent<Render>(out val3, true))
			{
				debugInfo.HasLineOfSight = true;
				return true;
			}
			Vector2 vector = new Vector2(val2.WorldPosition.X, val2.WorldPosition.Y);
			Vector2 vector2 = new Vector2(val3.WorldPosition.X, val3.WorldPosition.Y);
			float worldToGridConvertor = val.WorldToGridConvertor;
			Vector2 vector3 = new Vector2(vector.X / worldToGridConvertor, vector.Y / worldToGridConvertor);
			Vector2 vector4 = new Vector2(vector2.X / worldToGridConvertor, vector2.Y / worldToGridConvertor);
			debugInfo.StartGridPos = vector3;
			debugInfo.EndGridPos = vector4;
			debugInfo.HasLineOfSight = HasLineOfSightGridWithDebug(vector3, vector4, val.GridWalkableData, val.TerrainMetadata.BytesPerRow, tolerance, debugInfo);
			return debugInfo.HasLineOfSight;
		}
		catch (Exception ex)
		{
			Console.WriteLine("Error checking line of sight: " + ex.Message);
			debugInfo.HasLineOfSight = true;
			return true;
		}
	}

	private static bool HasLineOfSightGrid(Vector2 start, Vector2 end, byte[] walkableData, int bytesPerRow, float tolerance)
	{
		if (walkableData == null || bytesPerRow <= 0)
		{
			return true;
		}
		int num = (int)start.X;
		int num2 = (int)start.Y;
		int num3 = (int)end.X;
		int num4 = (int)end.Y;
		int num5 = Math.Abs(num3 - num);
		int num6 = Math.Abs(num4 - num2);
		int num7 = ((num < num3) ? 1 : (-1));
		int num8 = ((num2 < num4) ? 1 : (-1));
		int num9 = num5 - num6;
		int num10 = num;
		int num11 = num2;
		int num12 = 0;
		while (true)
		{
			if (!IsWalkable(num10, num11, walkableData, bytesPerRow))
			{
				num12++;
				if ((float)num12 > tolerance)
				{
					return false;
				}
			}
			if (num10 == num3 && num11 == num4)
			{
				break;
			}
			int num13 = 2 * num9;
			if (num13 > -num6)
			{
				num9 -= num6;
				num10 += num7;
			}
			if (num13 < num5)
			{
				num9 += num5;
				num11 += num8;
			}
		}
		return true;
	}

	private static bool HasLineOfSightGridWithDebug(Vector2 start, Vector2 end, byte[] walkableData, int bytesPerRow, float tolerance, LineOfSightDebugInfo debugInfo)
	{
		if (walkableData == null || bytesPerRow <= 0)
		{
			return true;
		}
		int num = (int)start.X;
		int num2 = (int)start.Y;
		int num3 = (int)end.X;
		int num4 = (int)end.Y;
		int num5 = Math.Abs(num3 - num);
		int num6 = Math.Abs(num4 - num2);
		int num7 = ((num < num3) ? 1 : (-1));
		int num8 = ((num2 < num4) ? 1 : (-1));
		int num9 = num5 - num6;
		int num10 = num;
		int num11 = num2;
		int num12 = 0;
		while (true)
		{
			Vector2 item = new Vector2(num10, num11);
			debugInfo.PathPositions.Add(item);
			if (!IsWalkable(num10, num11, walkableData, bytesPerRow))
			{
				num12++;
				debugInfo.BlockedPositions.Add(item);
				if ((float)num12 > tolerance)
				{
					debugInfo.BlockedTileCount = num12;
					return false;
				}
			}
			if (num10 == num3 && num11 == num4)
			{
				break;
			}
			int num13 = 2 * num9;
			if (num13 > -num6)
			{
				num9 -= num6;
				num10 += num7;
			}
			if (num13 < num5)
			{
				num9 += num5;
				num11 += num8;
			}
		}
		debugInfo.BlockedTileCount = num12;
		return true;
	}

	private static bool IsWalkable(int gridX, int gridY, byte[] walkableData, int bytesPerRow)
	{
		try
		{
			int num = gridY * bytesPerRow + gridX / 2;
			if (num < 0 || num >= walkableData.Length)
			{
				return false;
			}
			int num2 = ((gridX % 2 != 0) ? 4 : 0);
			return ((walkableData[num] >> num2) & 0xF) != 0;
		}
		catch
		{
			return false;
		}
	}
}
