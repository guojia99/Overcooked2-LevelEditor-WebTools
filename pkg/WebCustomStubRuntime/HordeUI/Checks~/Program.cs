using System;
using CustomStub;

internal static class Program
{
    private static int s_checks;

    private static void Near(float actual, float expected, string message)
    {
        if (Math.Abs(actual - expected) > 0.002f)
            throw new Exception(message + " expected=" + expected + " actual=" + actual);
        s_checks++;
    }

    private static void Contained(HordeOrderUIBounds visual, HordeOrderUIBounds available)
    {
        if (visual.MinX < available.MinX - 0.002f || visual.MinY < available.MinY - 0.002f
            || visual.MaxX > available.MaxX + 0.002f || visual.MaxY > available.MaxY + 0.002f)
            throw new Exception("Card crossed the viewport");
        s_checks++;
    }

    private static HordeOrderUIBounds Move(HordeOrderUIBounds visual, float x, float y)
    {
        return new HordeOrderUIBounds(visual.MinX + x, visual.MinY + y, visual.MaxX + x, visual.MaxY + y);
    }

    private static HordeOrderUIBounds Scale(HordeOrderUIBounds visual, float scale)
    {
        return new HordeOrderUIBounds(visual.MinX * scale, visual.MinY * scale, visual.MaxX * scale, visual.MaxY * scale);
    }

    private static HordeOrderUIBounds Place(HordeOrderUIBounds visual, HordeOrderUIBounds available, float anchorX, float anchorY)
    {
        float x, y;
        HordeOrderUIGeometry.Place(visual, available, anchorX, anchorY, 8f, out x, out y);
        return Move(visual, x, y);
    }

    private static void Main()
    {
        var available = new HordeOrderUIBounds(8f, 8f, 1912f, 1072f);
        // The top dish extends left of the recipe tile root.
        var card = new HordeOrderUIBounds(-88f, -2f, 220f, 104f);
        var placed = Place(card, available, 900f, 400f);
        Near((placed.MinX + placed.MaxX) * 0.5f, 900f, "Visual center follows the door");
        Near(placed.MinY, 408f, "Card bottom clears the anchor");
        Near(HordeOrderUIGeometry.Fit(card, available), 1f, "A normal card keeps native scale");

        foreach (var x in new[] { -100f, 0f, 960f, 1920f, 2020f })
            foreach (var y in new[] { -100f, 0f, 540f, 1080f, 1180f })
                Contained(Place(card, available, x, y), available);

        var letterbox = available.Intersect(new HordeOrderUIBounds(240f, 0f, 1680f, 1080f));
        Contained(Place(card, letterbox, 1890f, 900f), letterbox);
        Near(letterbox.MaxX, 1680f, "Game viewport intersects the canvas");

        var wideCard = new HordeOrderUIBounds(-400f, -40f, 3600f, 760f);
        var scale = HordeOrderUIGeometry.Fit(wideCard, available);
        var fitted = Scale(wideCard, scale);
        Near(scale, available.Width / wideCard.Width, "Oversized menu fits uniformly");
        Near(fitted.Width / fitted.Height, wideCard.Width / wideCard.Height, "Fit preserves aspect ratio");
        Contained(Place(fitted, available, 1880f, 1040f), available);
        Near(HordeOrderUIGeometry.Fit(card, available), 1f, "A later short recipe recovers native scale");

        var animated = Place(card, available, 920f, 388f);
        Near(animated.MinX - placed.MinX, 20f, "Native animation X delta survives placement");
        Near(animated.MinY - placed.MinY, -12f, "Native animation Y delta survives placement");
        var repeated = Place(card, available, 900f, 400f);
        Near(repeated.MinX, placed.MinX, "Repeated render callbacks do not accumulate X");
        Near(repeated.MinY, placed.MinY, "Repeated render callbacks do not accumulate Y");
        Near(new HordeOrderUIBounds(0f, 0f, 4f, 4f).Inset(8f, 8f).Width, 2f, "Tiny viewports retain an interior");
        Near(HordeOrderUIGeometry.Fit(new HordeOrderUIBounds(float.NaN, 0f, 20f, 20f), available), 1f, "Invalid geometry does not create NaN scale");

        var random = new Random(1072);
        for (var i = 0; i < 5000; i++)
        {
            var viewport = new HordeOrderUIBounds(40f, 70f, 440f + (float)random.NextDouble() * 1600f,
                270f + (float)random.NextDouble() * 900f);
            var visual = new HordeOrderUIBounds(-250f, -150f, 30f + (float)random.NextDouble() * 5000f,
                50f + (float)random.NextDouble() * 1800f);
            var fit = HordeOrderUIGeometry.Fit(visual, viewport);
            var result = Place(Scale(visual, fit), viewport,
                -1000f + (float)random.NextDouble() * 4000f, -600f + (float)random.NextDouble() * 2400f);
            Contained(result, viewport);
        }
        Console.WriteLine("Horde order UI geometry passed " + s_checks + " checks.");
        RenderChecks.Run();
    }
}
