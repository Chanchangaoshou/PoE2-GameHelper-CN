using System;
using System.Collections.Generic;
using System.Numerics;
using GameHelper.RemoteObjects.Components;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using GameOffsets.Objects.States.InGameState;

namespace RunecraftHelper;

public static class LineWalker
{
	public struct LineResult
	{
		public bool IsClear;

		public int BlockedCells;

		public int TotalCells;
	}

	public static bool IsWalkable(byte[] walkableData, int bytesPerRow, int x, int y, HashSet<(int, int)>? doorOverrides = null)
	{
		if (doorOverrides != null && doorOverrides.Contains((x, y)))
		{
			return true;
		}
		int num = y * bytesPerRow + x / 2;
		if ((uint)num >= (uint)walkableData.Length)
		{
			return false;
		}
		int num2 = (((x & 1) != 0) ? 4 : 0);
		return ((walkableData[num] >> num2) & 0xF) != 0;
	}

	public static LineResult CheckLine(byte[] walkableData, int bytesPerRow, Vector2 start, Vector2 end, HashSet<(int, int)>? doorOverrides = null)
	{
		return CheckLine(walkableData, bytesPerRow, (int)Math.Round(start.X), (int)Math.Round(start.Y), (int)Math.Round(end.X), (int)Math.Round(end.Y), doorOverrides);
	}

	public static LineResult CheckLine(byte[] walkableData, int bytesPerRow, int x0, int y0, int x1, int y1, HashSet<(int, int)>? doorOverrides = null)
	{
		LineResult result = new LineResult
		{
			IsClear = true
		};
		int num = Math.Abs(x1 - x0);
		int num2 = Math.Abs(y1 - y0);
		int num3 = ((x0 < x1) ? 1 : (-1));
		int num4 = ((y0 < y1) ? 1 : (-1));
		int num5 = num - num2;
		int num6 = x0;
		int num7 = y0;
		while (true)
		{
			result.TotalCells++;
			if (!IsWalkable(walkableData, bytesPerRow, num6, num7, doorOverrides))
			{
				result.IsClear = false;
				result.BlockedCells++;
			}
			if (num6 == x1 && num7 == y1)
			{
				break;
			}
			int num8 = num5 * 2;
			if (num8 > -num2)
			{
				num5 -= num2;
				num6 += num3;
			}
			if (num8 < num)
			{
				num5 += num;
				num7 += num4;
			}
		}
		return result;
	}

	public static HashSet<(int, int)>? BuildDoorOverrideMap(AreaInstance areaInstance)
	{
		HashSet<(int, int)> overrides = null;
		foreach (KeyValuePair<EntityNodeKey, Entity> awakeEntity in areaInstance.AwakeEntities)
		{
			Entity value = awakeEntity.Value;
			if (value.TryGetComponent<TriggerableBlockage>(out TriggerableBlockage _))
			{
				if (value.TryGetComponent<Render>(out Render component2))
				{
					MarkArea((int)Math.Round(component2.GridPosition.X), (int)Math.Round(component2.GridPosition.Y));
				}
				continue;
			}
			string path = value.Path;
			if (!string.IsNullOrEmpty(path) && path.Contains("Door", StringComparison.OrdinalIgnoreCase) && value.TryGetComponent<Render>(out Render component3))
			{
				MarkArea((int)Math.Round(component3.GridPosition.X), (int)Math.Round(component3.GridPosition.Y));
			}
		}
		return overrides;
		void MarkArea(int gx, int gy)
		{
			if (overrides == null)
			{
				overrides = new HashSet<(int, int)>();
			}
			for (int i = -2; i <= 2; i++)
			{
				for (int j = -2; j <= 2; j++)
				{
					overrides.Add((gx + i, gy + j));
				}
			}
		}
	}
}
