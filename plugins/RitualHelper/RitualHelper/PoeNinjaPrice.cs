namespace RitualHelper;

public class PoeNinjaPrice
{
	public double Price { get; set; }

	public double PriceChaos { get; set; }

	public string Currency { get; set; } = "ex";

	public double? MaxVolumeRate { get; set; }

	public string MaxVolumeCurrency { get; set; } = string.Empty;

	public double? TotalChange { get; set; }

	public double? Volume { get; set; }

	public string ExchangeRateDisplay { get; set; } = string.Empty;

	public string ChangePercentDisplay { get; set; } = string.Empty;

	public string VolumeDisplay { get; set; } = string.Empty;
}
