using System;
using GameHelper.RemoteObjects.Components;
using GameOffsets.Objects.Components;

namespace Autopot;

internal readonly struct VitalsSnapshot(int hp, int es, int mp, int hybrid, bool hasEnergyShield, bool valid)
{
	public readonly int HpPercent = hp;

	public readonly int EsPercent = es;

	public readonly int MpPercent = mp;

	public readonly int HybridPercent = hybrid;

	public readonly bool HasEnergyShield = hasEnergyShield;

	public readonly bool Valid = valid;

	public static VitalsSnapshot FromLife(Life life)
	{
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		if (life == null)
		{
			return new VitalsSnapshot(0, 0, 0, 0, hasEnergyShield: false, valid: false);
		}
		VitalStruct val = life.Health;
		int hp = val.CurrentInPercent();
		val = life.EnergyShield;
		int es = val.CurrentInPercent();
		val = life.Mana;
		int mp = val.CurrentInPercent();
		int hybrid = EffectiveHybridPercent(life.Health, life.EnergyShield);
		bool hasEnergyShield = life.EnergyShield.Total > 0;
		return new VitalsSnapshot(hp, es, mp, hybrid, hasEnergyShield, valid: true);
	}

	private static int EffectiveHybridPercent(VitalStruct health, VitalStruct es)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		int num = health.Current + es.Current;
		int num2 = health.Unreserved + es.Unreserved;
		if (num2 <= 0)
		{
			return 0;
		}
		return (int)Math.Round(100.0 * (double)num / (double)num2);
	}
}
