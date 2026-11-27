using Berwick.Core;

// Uses the existing native Counter food effect only. The pair differs solely in that effect.
internal static class FoodControlFixtures
{
    internal static void Create(InspectionResult disc, string folder, string edition)
    {
        const int dish = 2;
        var baseline = new EditSession(disc);
        if (!disc.DishBytes.ContainsKey(dish)) throw new InvalidOperationException("Dish 2 unavailable.");
        var off = new List<FieldEdit>();
        var on = new List<FieldEdit>();
        for (int taste = 0; taste < DishData.Sets; taste++)
        {
            int slot = -1;
            int counterCount = 0;
            for (int i = 0; i < DishData.Pairs; i++)
            {
                int code = baseline.Value(EditSession.Dishes, dish, $"effect{taste}{i}");
                if (code == 10) throw new InvalidOperationException("Alternate Counter code already present in control dish.");
                if (code == 29) { slot = i; counterCount++; }
            }
            if (counterCount > 1) throw new InvalidOperationException("Duplicate Counter codes in control dish.");
            if (slot < 0)
                for (int i = 0; i < DishData.Pairs; i++)
                    if (baseline.Value(EditSession.Dishes, dish, $"effect{taste}{i}") == 0 && baseline.Value(EditSession.Dishes, dish, $"amount{taste}{i}") == 0) { slot = i; break; }
            if (slot < 0) throw new InvalidOperationException("No empty or existing Counter slot in the control dish.");
            off.Add(new(EditSession.Dishes, dish, $"effect{taste}{slot}", 0));
            off.Add(new(EditSession.Dishes, dish, $"amount{taste}{slot}", 0));
            on.Add(new(EditSession.Dishes, dish, $"effect{taste}{slot}", 29));
            on.Add(new(EditSession.Dishes, dish, $"amount{taste}{slot}", 1));
        }
        void Save(string name, List<FieldEdit> edits)
        {
            var session = new EditSession(disc);
            session.Apply(edits);
            var reopened = EditSession.FromJson(disc, session.ToJson());
            foreach (var e in edits)
                if (reopened.Value(e.Table, e.Id, e.Field) != e.Value) throw new InvalidOperationException("Food control readback failed.");
            session.Save(Path.Combine(folder, $"{name}-{edition}.bwproj"));
        }
        Save("Food-Counter-Off", off);
        Save("Food-Counter-On", on);
        File.WriteAllText(Path.Combine(folder, $"Food-Control-{edition}.txt"),
            $"Dish {dish}: {DishData.Name(dish)}. All three tastes. Existing Counter food effect 29 only; no new native skill or rule. Other dish fields unchanged. Choose a unit without other Counter sources. Use the same unit and taste in each image.");
    }
}
