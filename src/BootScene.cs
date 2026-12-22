// StoraNow 부팅 애니메이션 장면 (NowKit/Boot/gen_boot.py 가 만든 파일. 고치려면 거기서)
internal static class BootScene
{
    public static readonly int Light = 0xFFB52E, Dark = 0xE07400, Ms = 980;
    public static readonly string[] Parts =
    {
        "S|M35,40a19,6.5 0 1,0 38,0a19,6.5 0 1,0 -38,0|y 60 360 -22 0 b",
        "S|M35,40v27a19,6.5 0 0,0 38,0v-27|tr 160 560 0 1 io",
        "S|M35,53.5a19,6.5 0 0,0 38,0|y 440 700 13.5 0 b;a 440 560 0 1",
        "F|M60,66a3,3 0 1,0 6,0a3,3 0 1,0 -6,0z|p 63 66;s 680 880 0 1 b",
        "W|690",
    };
}
