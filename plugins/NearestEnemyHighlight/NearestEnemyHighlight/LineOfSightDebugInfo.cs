using System.Collections.Generic;
using System.Numerics;

namespace NearestEnemyHighlight;

public class LineOfSightDebugInfo
{
	public bool HasLineOfSight { get; set; }

	public List<Vector2> BlockedPositions { get; set; } = new List<Vector2>();

	public List<Vector2> PathPositions { get; set; } = new List<Vector2>();

	public int BlockedTileCount { get; set; }

	public float ToleranceUsed { get; set; }

	public Vector2 StartGridPos { get; set; }

	public Vector2 EndGridPos { get; set; }
}
