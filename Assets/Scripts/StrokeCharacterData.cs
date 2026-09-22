using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

[Serializable]
public sealed class StrokePointData
{
    public float x;
    public float y;
}

[Serializable]
public sealed class StrokePathData
{
    public int strokeIndex;
    public List<StrokePointData> points = new List<StrokePointData>();
}

[Serializable]
public sealed class StrokeCharacterData
{
    public string character;
    public int coordinateSize = 1024;
    public List<StrokePathData> strokes = new List<StrokePathData>();
}

[Serializable]
public sealed class StrokeCharacterDocument
{
    public StrokeCharacterData data = new StrokeCharacterData();
}

[Serializable]
public sealed class StrokeArticleDocument
{
    public string articleId;
    public int coordinateSize = 1024;
    public List<StrokeCharacterData> characters = new List<StrokeCharacterData>();
}

public static class StrokeCharacterDataUtility
{
    public static bool TryGetSingleCharacter(string value, out char character)
    {
        character = '\0';
        if (string.IsNullOrEmpty(value)) return false;

        int textElementCount = StringInfo.ParseCombiningCharacters(value).Length;
        if (textElementCount != 1) return false;

        character = value[0];
        return !char.IsWhiteSpace(character) && !char.IsPunctuation(character);
    }

    public static Vector2 NormalizePoint(StrokePointData point, float coordinateSize)
    {
        if (point == null || coordinateSize <= 0f) return Vector2.zero;
        return new Vector2(point.x / coordinateSize, 1f - point.y / coordinateSize);
    }
}
