using System;
using System.IO;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests.Tennis;

/// <summary>
/// Writes everything that one sees and hears at the table into a folder, so that it can be drawn and listened to without
/// the game. Only when the environment variable TENNIS_LOOK names one.
/// </summary>
internal static class LookPictures
{
    public static void Write()
    {
        string folder = Environment.GetEnvironmentVariable("TENNIS_LOOK");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }
        LookSheets.Write(folder);
        Picture(folder, "top", TennisPaint.TopWidth, TennisPaint.TopHeight, TennisPaint.TableTop());
        Picture(folder, "net", TennisPaint.NetWidth, TennisPaint.NetRows, TennisPaint.Net());
        Shape(folder, "table", TennisShapes.Table());
        Shape(folder, "tabletop", TennisShapes.TableTop());
        Shape(folder, "netting", TennisShapes.Net());
        Shape(folder, "ball", TennisShapes.Ball());
        Shape(folder, "marks", TennisShapes.Marks());
        Shape(folder, "rings", TennisShapes.Rings());
        Shape(folder, "shade", TennisShapes.Shade());
        Shape(folder, "hall", TennisShapes.Hall());
        foreach (BatKind kind in Enum.GetValues(typeof(BatKind)))
        {
            Shape(folder, "bat" + (int)kind, TennisShapes.Bat(kind));
        }
        Shape(folder, "battwo", TennisShapes.Bat(new Rubbers(BatKind.Spinny, BatKind.LongPimples)));
        for (int i = 0; i < TennisNotes.Count; i++)
        {
            File.WriteAllBytes(Path.Combine(folder, $"{TennisNotes.Of(i, out int step, out int version)}{step}-{version}.pcm"), TennisNotes.Make(i));
        }
        Shape(folder, "batglove", TennisShapes.BatGlove());
        Shape(folder, "batpen", TennisShapes.BatGlove(false, true));
        Shape(folder, "batpenleft", TennisShapes.BatGlove(true, true));
        foreach (TennisShapes.Grip grip in Enum.GetValues(typeof(TennisShapes.Grip)))
        {
            Shape(folder, "glove" + (int)grip, TennisShapes.Glove(grip));
        }
    }

    private static void Shape(string folder, string name, TennisShape shape)
    {
        using var file = new BinaryWriter(File.Create(Path.Combine(folder, name + ".shape")));
        file.Write(shape.Corners.Count);
        file.Write(shape.Spots.Count);
        file.Write(shape.Order.Count);
        foreach (Vector3 at in shape.Corners)
        {
            file.Write(at.x);
            file.Write(at.y);
            file.Write(at.z);
        }
        foreach (Color color in shape.Colors)
        {
            file.Write(color.r);
            file.Write(color.g);
            file.Write(color.b);
            file.Write(color.a);
        }
        foreach (Vector2 spot in shape.Spots)
        {
            file.Write(spot.x);
            file.Write(spot.y);
        }
        shape.Order.ForEach(file.Write);
    }

    private static void Picture(string folder, string name, int width, int height, Color32[] pixels)
    {
        using var file = new BinaryWriter(File.Create(Path.Combine(folder, name + ".rgba")));
        file.Write(width);
        file.Write(height);
        foreach (Color32 pixel in pixels)
        {
            file.Write(pixel.r);
            file.Write(pixel.g);
            file.Write(pixel.b);
            file.Write(pixel.a);
        }
    }
}
