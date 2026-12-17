using System;
using System.Collections.Generic;
using System.Numerics;

namespace RunecraftHelper;

public static class WalkablePathfinder
{
	public const int DefaultMaxIterations = 1000000;

	public const float DefaultMaxDistance = 2500f;

	public const int DefaultSnapRadius = 300;

	private static readonly (int dx, int dy, float cost)[] Neighbors = new (int, int, float)[8]
	{
		(0, -1, 1f),
		(1, -1, 1.4142135f),
		(1, 0, 1f),
		(1, 1, 1.4142135f),
		(0, 1, 1f),
		(-1, 1, 1.4142135f),
		(-1, 0, 1f),
		(-1, -1, 1.4142135f)
	};

	public static List<Vector2>? FindPath(byte[] walkableData, int bytesPerRow, Vector2 start, Vector2 end, HashSet<(int, int)>? doorOverrides = null, int maxIterations = 1000000, float maxCost = float.MaxValue)
	{
		return FindPath(walkableData, bytesPerRow, (int)Math.Round(start.X), (int)Math.Round(start.Y), (int)Math.Round(end.X), (int)Math.Round(end.Y), doorOverrides, maxIterations, maxCost);
	}

	public static List<Vector2>? FindPath(byte[] walkableData, int bytesPerRow, int startX, int startY, int endX, int endY, HashSet<(int, int)>? doorOverrides = null, int maxIterations = 1000000, float maxCost = float.MaxValue)
	{
		if (!LineWalker.IsWalkable(walkableData, bytesPerRow, startX, startY, doorOverrides) && !TryFindNearestWalkable(walkableData, bytesPerRow, startX, startY, doorOverrides, out startX, out startY))
		{
			return null;
		}
		if (MathF.Sqrt((endX - startX) * (endX - startX) + (endY - startY) * (endY - startY)) > 2500f)
		{
			return null;
		}
		if (!LineWalker.IsWalkable(walkableData, bytesPerRow, endX, endY, doorOverrides) && !TryFindNearestWalkable(walkableData, bytesPerRow, endX, endY, doorOverrides, out endX, out endY))
		{
			return null;
		}
		if (startX == endX && startY == endY)
		{
			return new List<Vector2>
			{
				new Vector2(startX, startY)
			};
		}
		(int, int) tuple = (startX, startY);
		(int, int) tuple2 = (endX, endY);
		PriorityQueue<(int, int), float> priorityQueue = new PriorityQueue<(int, int), float>();
		Dictionary<(int, int), (int, int)> dictionary = new Dictionary<(int, int), (int, int)>();
		Dictionary<(int, int), float> dictionary2 = new Dictionary<(int, int), float>();
		dictionary2[tuple] = 0f;
		priorityQueue.Enqueue(tuple, Heuristic(startX, startY));
		int num = 0;
		while (priorityQueue.Count > 0 && num < maxIterations)
		{
			num++;
			if (!priorityQueue.TryDequeue(out var element, out var priority))
			{
				break;
			}
			if (priority > maxCost)
			{
				return null;
			}
			(int, int) tuple3 = element;
			(int, int) tuple4 = tuple2;
			if (tuple3.Item1 == tuple4.Item1 && tuple3.Item2 == tuple4.Item2)
			{
				List<Vector2> rawPath = ReconstructPath(dictionary, element, tuple);
				return SmoothPath(walkableData, bytesPerRow, rawPath, doorOverrides);
			}
			float num2 = dictionary2[element];
			(int, int, float)[] neighbors = Neighbors;
			for (int i = 0; i < neighbors.Length; i++)
			{
				(int, int, float) tuple5 = neighbors[i];
				int item = tuple5.Item1;
				int item2 = tuple5.Item2;
				float item3 = tuple5.Item3;
				int num3 = element.Item1 + item;
				int num4 = element.Item2 + item2;
				if (LineWalker.IsWalkable(walkableData, bytesPerRow, num3, num4, doorOverrides) && (item == 0 || item2 == 0 || (LineWalker.IsWalkable(walkableData, bytesPerRow, element.Item1 + item, element.Item2, doorOverrides) && LineWalker.IsWalkable(walkableData, bytesPerRow, element.Item1, element.Item2 + item2, doorOverrides))))
				{
					(int, int) tuple6 = (num3, num4);
					float num5 = num2 + item3;
					if (!dictionary2.TryGetValue(tuple6, out var value) || num5 < value)
					{
						dictionary[tuple6] = element;
						dictionary2[tuple6] = num5;
						float priority2 = num5 + Heuristic(num3, num4);
						priorityQueue.Enqueue(tuple6, priority2);
					}
				}
			}
		}
		return null;
		float Heuristic(int x, int y)
		{
			int num6 = endX - x;
			int num7 = endY - y;
			return MathF.Sqrt(num6 * num6 + num7 * num7);
		}
	}

	public static float FindPathCost(byte[] walkableData, int bytesPerRow, Vector2 start, Vector2 end, HashSet<(int, int)>? doorOverrides = null, int maxIterations = 1000000)
	{
		int resultX = (int)Math.Round(start.X);
		int resultY = (int)Math.Round(start.Y);
		int endX = (int)Math.Round(end.X);
		int endY = (int)Math.Round(end.Y);
		if (!LineWalker.IsWalkable(walkableData, bytesPerRow, resultX, resultY, doorOverrides) && !TryFindNearestWalkable(walkableData, bytesPerRow, resultX, resultY, doorOverrides, out resultX, out resultY))
		{
			return -1f;
		}
		if (!LineWalker.IsWalkable(walkableData, bytesPerRow, endX, endY, doorOverrides) && !TryFindNearestWalkable(walkableData, bytesPerRow, endX, endY, doorOverrides, out endX, out endY))
		{
			return -1f;
		}
		if (resultX == endX && resultY == endY)
		{
			return 0f;
		}
		(int, int) tuple = (resultX, resultY);
		(int, int) tuple2 = (endX, endY);
		PriorityQueue<(int, int), float> priorityQueue = new PriorityQueue<(int, int), float>();
		Dictionary<(int, int), float> dictionary = new Dictionary<(int, int), float>();
		dictionary[tuple] = 0f;
		priorityQueue.Enqueue(tuple, Heuristic(resultX, resultY));
		int num = 0;
		while (priorityQueue.Count > 0 && num < maxIterations)
		{
			num++;
			(int, int) tuple3 = priorityQueue.Dequeue();
			(int, int) tuple4 = tuple3;
			(int, int) tuple5 = tuple2;
			if (tuple4.Item1 == tuple5.Item1 && tuple4.Item2 == tuple5.Item2)
			{
				return dictionary[tuple3];
			}
			float num2 = dictionary[tuple3];
			(int, int, float)[] neighbors = Neighbors;
			for (int i = 0; i < neighbors.Length; i++)
			{
				(int, int, float) tuple6 = neighbors[i];
				int item = tuple6.Item1;
				int item2 = tuple6.Item2;
				float item3 = tuple6.Item3;
				int num3 = tuple3.Item1 + item;
				int num4 = tuple3.Item2 + item2;
				if (LineWalker.IsWalkable(walkableData, bytesPerRow, num3, num4, doorOverrides) && (item == 0 || item2 == 0 || (LineWalker.IsWalkable(walkableData, bytesPerRow, tuple3.Item1 + item, tuple3.Item2, doorOverrides) && LineWalker.IsWalkable(walkableData, bytesPerRow, tuple3.Item1, tuple3.Item2 + item2, doorOverrides))))
				{
					(int, int) tuple7 = (num3, num4);
					float num5 = num2 + item3;
					if (!dictionary.TryGetValue(tuple7, out var value) || num5 < value)
					{
						dictionary[tuple7] = num5;
						priorityQueue.Enqueue(tuple7, num5 + Heuristic(num3, num4));
					}
				}
			}
		}
		return -1f;
		float Heuristic(int x, int y)
		{
			int num6 = endX - x;
			int num7 = endY - y;
			return MathF.Sqrt(num6 * num6 + num7 * num7);
		}
	}

	private static bool TryFindNearestWalkable(byte[] walkableData, int bytesPerRow, int x, int y, HashSet<(int, int)>? doorOverrides, out int resultX, out int resultY, int maxRadius = 300)
	{
		if (LineWalker.IsWalkable(walkableData, bytesPerRow, x, y, doorOverrides))
		{
			resultX = x;
			resultY = y;
			return true;
		}
		for (int i = 1; i <= maxRadius; i++)
		{
			for (int j = -i; j <= i; j++)
			{
				if (LineWalker.IsWalkable(walkableData, bytesPerRow, x + j, y - i, doorOverrides))
				{
					resultX = x + j;
					resultY = y - i;
					return true;
				}
				if (LineWalker.IsWalkable(walkableData, bytesPerRow, x + j, y + i, doorOverrides))
				{
					resultX = x + j;
					resultY = y + i;
					return true;
				}
			}
			for (int k = -i + 1; k <= i - 1; k++)
			{
				if (LineWalker.IsWalkable(walkableData, bytesPerRow, x - i, y + k, doorOverrides))
				{
					resultX = x - i;
					resultY = y + k;
					return true;
				}
				if (LineWalker.IsWalkable(walkableData, bytesPerRow, x + i, y + k, doorOverrides))
				{
					resultX = x + i;
					resultY = y + k;
					return true;
				}
			}
		}
		resultX = 0;
		resultY = 0;
		return false;
	}

	private static List<Vector2> ReconstructPath(Dictionary<(int x, int y), (int x, int y)> cameFrom, (int x, int y) current, (int x, int y) start)
	{
		List<Vector2> list = new List<Vector2>
		{
			new Vector2(current.x, current.y)
		};
		while (true)
		{
			(int, int) tuple = current;
			(int, int) tuple2 = start;
			if (tuple.Item1 == tuple2.Item1 && tuple.Item2 == tuple2.Item2)
			{
				break;
			}
			current = cameFrom[current];
			list.Add(new Vector2(current.x, current.y));
		}
		list.Reverse();
		return list;
	}

	internal static List<Vector2> SmoothPath(byte[] walkableData, int bytesPerRow, List<Vector2> rawPath, HashSet<(int, int)>? doorOverrides = null)
	{
		if (rawPath.Count <= 2)
		{
			return rawPath;
		}
		List<Vector2> list = new List<Vector2> { rawPath[0] };
		int num = 0;
		while (num < rawPath.Count - 1)
		{
			int num2 = num + 1;
			for (int num3 = rawPath.Count - 1; num3 > num; num3--)
			{
				if (LineWalker.CheckLine(walkableData, bytesPerRow, rawPath[num], rawPath[num3], doorOverrides).IsClear)
				{
					num2 = num3;
					break;
				}
			}
			num = num2;
			list.Add(rawPath[num]);
		}
		return list;
	}
}
