namespace RadioFreeDAM.App.Models;

/// <summary>Emisora con su posición en el ranking de "lo más escuchado cerca de ti".</summary>
public class RankedStation(int rank, Station station)
{
    public int Rank { get; } = rank;
    public Station Station { get; } = station;
    public string RankText => Rank.ToString();

    /// <summary>Distancia si la sabemos; si no, escuchas de hoy.</summary>
    public string MetaText => Station.DistanceText ?? Station.PopularityText;
}
