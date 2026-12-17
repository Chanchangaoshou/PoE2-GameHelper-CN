using System;
using System.Collections.Generic;
using System.Numerics;

namespace RunecraftHelper;

internal static class ExpeditionPlacement
{
	internal readonly struct Target
	{
		internal Vector2 Pos { get; }

		internal double Weight { get; }

		internal Target(Vector2 pos, double weight)
		{
			Pos = pos;
			Weight = weight;
		}
	}

	internal readonly struct Request
	{
		internal Vector2 Entry { get; init; }

		internal Vector2? Exit { get; init; }

		internal Vector2 Main { get; init; }

		internal double MainWeight { get; init; }

		internal IReadOnlyList<Target>? Bonus { get; init; }

		internal float Radius { get; init; }

		internal Func<Vector2, bool>? IsFeasible { get; init; }

		internal int AngularSamples { get; init; }
	}

	internal readonly struct Result
	{
		internal bool Found { get; init; }

		internal Vector2 Point { get; init; }

		internal double Weight { get; init; }

		internal int Captured { get; init; }

		internal string Dbg { get; init; }
	}

	private const double WeightEps = 1E-06;

	private const float DistEps = 0.001f;

	internal static Result Solve(in Request req)
	{
		float radius = req.Radius;
		if (radius <= 0f)
		{
			return default;
		}
		float r2 = radius * radius;
		IReadOnlyList<Target> bonus = req.Bonus ?? Array.Empty<Target>();
		Func<Vector2, bool> feasible = req.IsFeasible ?? ((Func<Vector2, bool>)((Vector2 _) => true));
		Vector2 toward = req.Exit ?? req.Entry;
		Vector2 main = req.Main;
		Vector2 entry = req.Entry;
		double mainWeight = req.MainWeight;
		Vector2 bestP = default;
		double bestW = double.NegativeInfinity;
		float bestTowardD = float.MaxValue;
		float bestEntryD = float.MaxValue;
		int bestCap = 0;
		bool found = false;
		Consider(req.Main);
		Vector2 vector = toward - req.Main;
		float num = vector.Length();
		if (num > 0.0001f)
		{
			Consider(req.Main + vector / num * (radius * 0.98f));
		}
		for (int num2 = 0; num2 < bonus.Count; num2++)
		{
			if (!(Dist2(req.Main, bonus[num2].Pos) > 2f * radius * (2f * radius)))
			{
				for (float num3 = 0.1f; num3 <= 0.90099996f; num3 += 0.2f)
				{
					Consider(Vector2.Lerp(req.Main, bonus[num2].Pos, num3));
				}
			}
		}
		float num4 = req.Main.X;
		float num5 = req.Main.Y;
		int num6 = 1;
		for (int num7 = 0; num7 < bonus.Count; num7++)
		{
			if (Dist2(req.Main, bonus[num7].Pos) <= 2f * radius * (2f * radius))
			{
				num4 += bonus[num7].Pos.X;
				num5 += bonus[num7].Pos.Y;
				num6++;
			}
		}
		if (num6 > 1)
		{
			Consider(new Vector2(num4 / (float)num6, num5 / (float)num6));
		}
		int num8 = ((req.AngularSamples > 0) ? req.AngularSamples : 16);
		Span<float> span = stackalloc float[3] { 0.95f, 0.6f, 0.3f };
		for (int num9 = 0; num9 < span.Length; num9++)
		{
			float num10 = span[num9];
			for (int num11 = 0; num11 < num8; num11++)
			{
				double num12 = Math.PI * 2.0 * (double)num11 / (double)num8;
				Consider(req.Main + new Vector2((float)Math.Cos(num12), (float)Math.Sin(num12)) * (radius * num10));
			}
		}
		if (!found)
		{
			return default;
		}
		return new Result
		{
			Found = true,
			Point = bestP,
			Weight = bestW,
			Captured = bestCap,
			Dbg = $"cover {bestCap} · {bestW:F0} ex · {bestTowardD:F0} to exit"
		};
		void Consider(Vector2 cand)
		{
			if (!(Dist2(cand, main) > r2) && feasible(cand))
			{
				double num13 = mainWeight;
				int num14 = 1;
				for (int i = 0; i < bonus.Count; i++)
				{
					if (Dist2(cand, bonus[i].Pos) <= r2)
					{
						num13 += bonus[i].Weight;
						num14++;
					}
				}
				float num15 = Vector2.Distance(cand, toward);
				float num16 = Vector2.Distance(cand, entry);
				if (Better(num13, num15, num16, bestW, bestTowardD, bestEntryD))
				{
					bestW = num13;
					bestTowardD = num15;
					bestEntryD = num16;
					bestP = cand;
					bestCap = num14;
					found = true;
				}
			}
		}
	}

	private static float Dist2(Vector2 a, Vector2 b)
	{
		float num = a.X - b.X;
		float num2 = a.Y - b.Y;
		return num * num + num2 * num2;
	}

	private static bool Better(double w, float towardD, float entryD, double bw, float bTowardD, float bEntryD)
	{
		if (w > bw + 1E-06)
		{
			return true;
		}
		if (w < bw - 1E-06)
		{
			return false;
		}
		if (towardD + 0.001f < bTowardD)
		{
			return true;
		}
		if (towardD - 0.001f > bTowardD)
		{
			return false;
		}
		return entryD + 0.001f < bEntryD;
	}
}
