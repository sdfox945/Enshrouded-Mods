namespace EmbervaleProvisions;

public sealed partial class EmbervaleProvisionsMod
{
    // References only. Audited Primary sequences with one consume event and a normal Food slot.
    private static Dictionary<uint, Provision> BuildCatalog()
    {
        var result = new Dictionary<uint, Provision>();
        void Include(uint effect, string category, params uint[] items)
        {
            foreach (uint item in items) result.Add(item, new Provision(item, effect, category));
        }

        // Egg
        Include(0x525d2bcb, "Food",
            0x7106e3cc, 0x43be4ab4);
        // Fish
        Include(0x2f0b243b, "Food",
            0xd25cabbe, 0x3fe67082, 0x0444b1a7, 0x6cdf6ab0, 0x27933fe7, 0x2255ff26,
            0x998983e9, 0xf854075d, 0x06818a26);
        // Fruit
        Include(0x4c958a05, "Food",
            0xcf65ebd7, 0x1025da05, 0x77b6f21b, 0x1a336c0a, 0xabec4aba, 0xfc3dad4f,
            0x665d41a0, 0x36acf603);
        // Grain Product
        Include(0x8ec2fe9e, "Food",
            0xb9e52caa, 0xc84ecf0a, 0xa94e9a40, 0x453042c0, 0x468fb0bc, 0xdbd3748e,
            0x7bac7d3a, 0x80c0308f, 0x883537d1, 0x2f1c7474, 0xffedc712);
        // Herb
        Include(0x99b72e4c, "Food",
            0x300c7868, 0x888c46fd, 0x7b1c9ff6, 0xcea600e9, 0xf927bc27, 0xd4577120,
            0xe1448d02, 0xcc0bf8ee);
        // Liquid
        Include(0xa162c0d2, "Drink",
            0xfadf8e20, 0x1a73be52, 0x5f8ff4c1, 0x696b947e, 0xe0f8d400, 0xb1cce55b,
            0xba986cb3, 0xa7fecb77, 0x56142d86, 0x9e1612bb, 0x2528cb97, 0xc2d07b8a,
            0xab457577, 0x63572dca, 0x8b59aafa, 0x04f579f5, 0x4b50d6aa);
        // Meat
        Include(0xf9b364f6, "Food",
            0x11940d5e, 0x9d06a938, 0x56a17a5b, 0xc9199bb0, 0x78e7c62b, 0x672a1d1d,
            0x0102fad6, 0xdf31ed48, 0x01dcf34f, 0x7c9f7632, 0x2657f258, 0x0dd5c70b);
        // Mushroom
        Include(0xc6a35bfe, "Food",
            0x23d06ec5, 0xc7f4b939, 0x1233cfa4, 0x7655ef78, 0xa9cc867d, 0x8cf3a59c,
            0x5a1c2f2f, 0xc3e08ac8, 0xa2f52d31, 0x223c0c0d, 0x785e67d0);
        // Night Plant
        Include(0x680aa521, "Food",
            0x910c1368, 0x9e9e9f2c, 0xbd24d89c, 0x22ffe61e, 0x27a25af7);
        // Sweet
        Include(0x2e02c35f, "Food",
            0x9270781a, 0x2cb0194d, 0x8e00a463, 0x0d89ee9b, 0xee607bdc, 0xd40370e4,
            0x8340d42a, 0x03e43609, 0x6b58413a, 0x0fcb5281);
        // Vegetable
        Include(0x0a42a9f9, "Food",
            0x41ebb2d4, 0xfc6438af, 0xb5ca45f6, 0x6447db8f, 0xf5d5c5e2, 0x3086213d,
            0x3dc85885, 0xd0716b86, 0xd32b42e1, 0x69529ea5, 0xf40a4e3f, 0xad27b1c5,
            0xa6807b30);
        return result;
    }
}
