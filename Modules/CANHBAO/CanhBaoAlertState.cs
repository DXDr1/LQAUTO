namespace LQAUTO.Modules.CanhBao;

public static class CanhBaoAlertState
{
    private static readonly object SyncRoot = new();
    private static bool _foodAlert;
    private static bool _waterAlert;
    private static int? _foodPercent;
    private static int? _waterPercent;
    private static bool _fishingOwnsFood;
    private static bool _fishingOwnsWater;

    public static void Update(bool foodAlert, bool waterAlert, int? foodPercent, int? waterPercent)
    {
        lock (SyncRoot)
        {
            _foodAlert = foodAlert;
            _waterAlert = waterAlert;
            _foodPercent = foodPercent;
            _waterPercent = waterPercent;
        }
    }

    public static (bool FoodAlert, bool WaterAlert) GetSnapshot()
    {
        lock (SyncRoot)
            return (_foodAlert, _waterAlert);
    }

    public static (int? FoodPercent, int? WaterPercent) GetPercentSnapshot()
    {
        lock (SyncRoot)
            return (_foodPercent, _waterPercent);
    }

    public static void SetFishingOverrides(bool food, bool water)
    {
        lock (SyncRoot)
        {
            _fishingOwnsFood = food;
            _fishingOwnsWater = water;
        }
    }

    public static (bool Food, bool Water) GetFishingOverrides()
    {
        lock (SyncRoot)
            return (_fishingOwnsFood, _fishingOwnsWater);
    }

    public static void Reset() => Update(false, false, null, null);
}
