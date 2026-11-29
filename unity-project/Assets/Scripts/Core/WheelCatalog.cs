using System;
using System.Collections.Generic;
using UnityEngine;

public static class WheelCatalog
{
    [Serializable]
    public class WheelInfo
    {
        public string id;
        public string name;
        public string description;
        public int price;
        public string prefab;
        public Color accent;
    }

    private static readonly List<WheelInfo> Wheels = new List<WheelInfo>
    {
        new WheelInfo
        {
            id = "stock", name = "Заводские спицы", description = "Оригинальные деревянные диски", price = 0,
            prefab = "", accent = new Color(0.66f, 0.55f, 0.34f)
        },
        new WheelInfo
        {
            id = "wheel_wire", name = "Проволочные спицы", description = "Лёгкий гоночный обод · 28 спиц", price = 900,
            prefab = "Wheels/wheel_wire", accent = new Color(0.62f, 0.66f, 0.68f)
        },
        new WheelInfo
        {
            id = "wheel_wood_sport", name = "Спортивные деревянные", description = "Усиленный обод · 12 спиц", price = 1600,
            prefab = "Wheels/wheel_wood_sport", accent = new Color(0.55f, 0.31f, 0.12f)
        },
        new WheelInfo
        {
            id = "wheel_steel_disc", name = "Стальные диски", description = "Прессованный стальной диск", price = 2400,
            prefab = "Wheels/wheel_steel_disc", accent = new Color(0.25f, 0.29f, 0.31f)
        }
    };

    public static IReadOnlyList<WheelInfo> All => Wheels;

    public static WheelInfo Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return Wheels.Find(wheel => wheel.id == id);
    }
}
