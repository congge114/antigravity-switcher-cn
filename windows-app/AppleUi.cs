using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AntigravitySwitcher
{
    internal enum BackdropMaterial
    {
        Liquid,
        Frosted,
        Opaque
    }

    internal enum ThemeAppearance
    {
        Dark,
        Light
    }

    internal enum AppleIconKind
    {
        None,
        Refresh,
        Plus,
        Save,
        Chart,
        Launch,
        Power,
        Sun,
        Moon,
        Gear,
        ChevronLeft
    }

    internal enum AppleButtonTone
    {
        Neutral,
        Accent,
        GhostDanger
    }

    internal interface IBackdropHost
    {
        Bitmap CurrentBackdrop { get; }
        Bitmap RawBackdrop { get; }
        ApplePalette CurrentPalette { get; }
    }

    internal sealed class ApplePalette
    {
        internal bool IsDark;
        internal BackdropMaterial Material;

        internal Color WindowBg;
        internal Color WindowTopGlow;
        internal Color WindowBorder;
        internal Color ControlStripBg;
        internal Color ControlStripBorder;
        internal Color ControlStripTopHighlight;

        internal Color CardBg;
        internal Color CardBgActive;
        internal Color CardBgHover;
        internal Color CardBgPressed;
        internal Color CardBorder;
        internal Color CardBorderTop;
        internal Color CardBorderActive;
        internal Color CardBorderActiveBottom;
        internal Color CardInnerSheen;
        internal Color Hairline;

        internal Color LabelPrimary;
        internal Color LabelSecondary;
        internal Color LabelTertiary;
        internal Color LabelQuaternary;

        internal Color SystemBlue;
        internal Color SystemBlueLight;
        internal Color SystemGreen;
        internal Color SystemOrange;
        internal Color SystemRed;
        internal Color SystemCyan;
        internal Color SystemAmberSoft;

        internal Color PillBg;
        internal Color PillBgHover;
        internal Color PillBgPressed;
        internal Color PillBorder;
        internal Color PillBorderTop;
        internal Color PillBorderHover;

        internal Color AccentPillBg;
        internal Color AccentPillBgHover;
        internal Color AccentPillBgPressed;
        internal Color AccentPillBorder;
        internal Color AccentPillBorderTop;
        internal Color AccentPillText;

        internal Color DangerBg;
        internal Color DangerBgHover;
        internal Color DangerBgPressed;
        internal Color DangerBorder;
        internal Color DangerBorderHover;
        internal Color DangerText;
        internal Color DangerTextHover;

        internal Color SwitchTrackOff;
        internal Color SwitchTrackOffHover;
        internal Color SwitchTrackOn;
        internal Color SwitchThumb;
        internal Color SwitchThumbShadow;

        internal Color SegmentedTrackBg;
        internal Color SegmentedTrackBorder;
        internal Color SegmentedThumbBg;
        internal Color SegmentedThumbBorder;
        internal Color SegmentedThumbShadow;

        internal Color RingTrack;
        internal Color BadgeActiveBg;
        internal Color BadgeActiveBorder;
        internal Color BadgeNeutralBg;
        internal Color BadgeSwitchBg;
        internal Color ActiveDotGlow;

        internal Color EmblemBgTop;
        internal Color EmblemBgBottom;
        internal Color EmblemRim;

        internal Color MenuBg;
        internal Color MenuHover;
        internal Color MenuBorder;
        internal Color MenuText;

        internal Color SpecularCornerLight;
        internal Color SpecularBounceLight;
        internal Color PointerGlowColor;
        internal Color RippleColor;

        internal Color QuotaColor(double percent)
        {
            return percent > 50 ? SystemGreen : percent >= 20 ? SystemOrange : SystemRed;
        }

        internal static ApplePalette Create(BackdropMaterial material, ThemeAppearance theme)
        {
            bool dark = theme == ThemeAppearance.Dark;
            var p = new ApplePalette { IsDark = dark, Material = material };

            if (dark)
            {
                p.LabelPrimary = Color.FromArgb(0xF8, 0xF8, 0xFA);
                p.LabelSecondary = Color.FromArgb(0xDF, 0xDF, 0xE6);
                p.LabelTertiary = Color.FromArgb(0xAB, 0xAB, 0xB5);
                p.LabelQuaternary = Color.FromArgb(0x7A, 0x7A, 0x84);

                p.SystemBlue = Color.FromArgb(0x0A, 0x84, 0xFF);
                p.SystemBlueLight = Color.FromArgb(0x5E, 0xB2, 0xFF);
                p.SystemGreen = Color.FromArgb(0x30, 0xD1, 0x58);
                p.SystemOrange = Color.FromArgb(0xFF, 0x9F, 0x0A);
                p.SystemRed = Color.FromArgb(0xFF, 0x45, 0x3A);
                p.SystemCyan = Color.FromArgb(0x64, 0xD2, 0xFF);
                p.SystemAmberSoft = Color.FromArgb(0xEC, 0xB2, 0x76);

                p.WindowBg = Color.FromArgb(0x14, 0x14, 0x16);
                p.WindowTopGlow = Color.FromArgb(0x1C, 0x1C, 0x20);
                p.SwitchTrackOn = p.SystemBlue;
                p.SwitchThumb = Color.FromArgb(0xFA, 0xFA, 0xFC);
                p.SwitchThumbShadow = Color.FromArgb(72, 0, 0, 0);
                p.ActiveDotGlow = Color.FromArgb(56, 0x30, 0xD1, 0x58);
                p.EmblemBgTop = Color.FromArgb(140, 0x44, 0x46, 0x54);
                p.EmblemBgBottom = Color.FromArgb(140, 0x22, 0x24, 0x2C);
                p.EmblemRim = Color.FromArgb(128, 255, 255, 255);

                p.MenuBg = Color.FromArgb(0x1E, 0x1E, 0x22);
                p.MenuHover = Color.FromArgb(0x30, 0x30, 0x38);
                p.MenuBorder = Color.FromArgb(0x3A, 0x3A, 0x44);
                p.MenuText = p.LabelPrimary;

                p.SpecularCornerLight = Color.FromArgb(165, 255, 255, 255);
                p.SpecularBounceLight = Color.FromArgb(88, 175, 220, 255);
                p.PointerGlowColor = Color.FromArgb(62, 255, 255, 255);
                p.RippleColor = Color.FromArgb(135, 255, 255, 255);

                if (material == BackdropMaterial.Opaque)
                {
                    p.WindowBorder = Color.FromArgb(0x30, 0x30, 0x36);
                    p.ControlStripBg = Color.FromArgb(0x1B, 0x1B, 0x1F);
                    p.ControlStripBorder = Color.FromArgb(0x2A, 0x2A, 0x31);
                    p.ControlStripTopHighlight = Color.FromArgb(0x36, 0x36, 0x3E);

                    p.CardBg = Color.FromArgb(0x1E, 0x1E, 0x22);
                    p.CardBgActive = Color.FromArgb(0x21, 0x22, 0x26);
                    p.CardBgHover = Color.FromArgb(0x26, 0x26, 0x2C);
                    p.CardBgPressed = Color.FromArgb(0x1A, 0x1A, 0x1E);
                    p.CardBorder = Color.FromArgb(0x2E, 0x2E, 0x34);
                    p.CardBorderTop = Color.FromArgb(0x3E, 0x3E, 0x46);
                    p.CardBorderActive = Color.FromArgb(0x2C, 0x6A, 0x46);
                    p.CardBorderActiveBottom = Color.FromArgb(0x22, 0x40, 0x30);
                    p.CardInnerSheen = Color.FromArgb(0, 255, 255, 255);
                    p.Hairline = Color.FromArgb(20, 255, 255, 255);

                    p.PillBg = Color.FromArgb(0x27, 0x27, 0x2C);
                    p.PillBgHover = Color.FromArgb(0x33, 0x33, 0x3A);
                    p.PillBgPressed = Color.FromArgb(0x20, 0x20, 0x25);
                    p.PillBorder = Color.FromArgb(0x38, 0x38, 0x40);
                    p.PillBorderTop = Color.FromArgb(0x48, 0x48, 0x52);
                    p.PillBorderHover = Color.FromArgb(0x56, 0x56, 0x62);

                    p.AccentPillBg = Color.FromArgb(0x18, 0x2C, 0x45);
                    p.AccentPillBgHover = Color.FromArgb(0x1F, 0x3A, 0x5B);
                    p.AccentPillBgPressed = Color.FromArgb(0x13, 0x23, 0x38);
                    p.AccentPillBorder = Color.FromArgb(0x29, 0x5B, 0x94);
                    p.AccentPillBorderTop = Color.FromArgb(0x3C, 0x7A, 0xC0);
                    p.AccentPillText = Color.FromArgb(0x6B, 0xB8, 0xFF);

                    p.DangerBg = Color.FromArgb(0x1E, 0x1E, 0x22);
                    p.DangerBgHover = Color.FromArgb(0x38, 0x1E, 0x20);
                    p.DangerBgPressed = Color.FromArgb(0x2C, 0x16, 0x18);
                    p.DangerBorder = Color.FromArgb(0x2E, 0x2E, 0x34);
                    p.DangerBorderHover = Color.FromArgb(0x6B, 0x30, 0x34);
                    p.DangerText = p.LabelTertiary;
                    p.DangerTextHover = Color.FromArgb(0xFF, 0x69, 0x61);

                    p.SwitchTrackOff = Color.FromArgb(0x3A, 0x3A, 0x40);
                    p.SwitchTrackOffHover = Color.FromArgb(0x46, 0x46, 0x4D);
                    p.SegmentedTrackBg = Color.FromArgb(0x1F, 0x1F, 0x24);
                    p.SegmentedTrackBorder = Color.FromArgb(0x30, 0x30, 0x38);
                    p.SegmentedThumbBg = Color.FromArgb(0x36, 0x36, 0x3F);
                    p.SegmentedThumbBorder = Color.FromArgb(0x4C, 0x4C, 0x58);
                    p.SegmentedThumbShadow = Color.FromArgb(65, 0, 0, 0);

                    p.RingTrack = Color.FromArgb(0x2D, 0x2D, 0x33);
                    p.BadgeActiveBg = Color.FromArgb(0x1B, 0x33, 0x24);
                    p.BadgeActiveBorder = Color.FromArgb(0x28, 0x5A, 0x3A);
                    p.BadgeNeutralBg = Color.FromArgb(0x2A, 0x2A, 0x30);
                    p.BadgeSwitchBg = Color.FromArgb(0x19, 0x2D, 0x46);
                    p.PointerGlowColor = Color.FromArgb(24, 255, 255, 255);
                    p.RippleColor = Color.FromArgb(64, 255, 255, 255);
                }
                else if (material == BackdropMaterial.Frosted)
                {
                    p.WindowBorder = Color.FromArgb(52, 255, 255, 255);
                    p.ControlStripBg = Color.FromArgb(124, 22, 22, 28);
                    p.ControlStripBorder = Color.FromArgb(34, 255, 255, 255);
                    p.ControlStripTopHighlight = Color.FromArgb(54, 255, 255, 255);

                    p.CardBg = Color.FromArgb(156, 24, 24, 30);
                    p.CardBgActive = Color.FromArgb(166, 24, 30, 28);
                    p.CardBgHover = Color.FromArgb(182, 36, 36, 44);
                    p.CardBgPressed = Color.FromArgb(178, 18, 18, 24);
                    p.CardBorder = Color.FromArgb(28, 255, 255, 255);
                    p.CardBorderTop = Color.FromArgb(60, 255, 255, 255);
                    p.CardBorderActive = Color.FromArgb(108, 0x30, 0xD1, 0x58);
                    p.CardBorderActiveBottom = Color.FromArgb(44, 0x30, 0xD1, 0x58);
                    p.CardInnerSheen = Color.FromArgb(12, 255, 255, 255);
                    p.Hairline = Color.FromArgb(24, 255, 255, 255);

                    p.PillBg = Color.FromArgb(132, 42, 42, 50);
                    p.PillBgHover = Color.FromArgb(168, 56, 56, 66);
                    p.PillBgPressed = Color.FromArgb(164, 28, 28, 36);
                    p.PillBorder = Color.FromArgb(34, 255, 255, 255);
                    p.PillBorderTop = Color.FromArgb(64, 255, 255, 255);
                    p.PillBorderHover = Color.FromArgb(88, 255, 255, 255);

                    p.AccentPillBg = Color.FromArgb(142, 18, 52, 92);
                    p.AccentPillBgHover = Color.FromArgb(174, 24, 68, 118);
                    p.AccentPillBgPressed = Color.FromArgb(172, 14, 38, 68);
                    p.AccentPillBorder = Color.FromArgb(92, 0x40, 0x9C, 0xFF);
                    p.AccentPillBorderTop = Color.FromArgb(142, 0x7A, 0xC0, 0xFF);
                    p.AccentPillText = Color.FromArgb(0x7A, 0xC2, 0xFF);

                    p.DangerBg = Color.FromArgb(114, 28, 28, 34);
                    p.DangerBgHover = Color.FromArgb(160, 72, 26, 30);
                    p.DangerBgPressed = Color.FromArgb(170, 54, 18, 22);
                    p.DangerBorder = Color.FromArgb(32, 255, 255, 255);
                    p.DangerBorderHover = Color.FromArgb(118, 0xFF, 0x5E, 0x57);
                    p.DangerText = p.LabelTertiary;
                    p.DangerTextHover = Color.FromArgb(0xFF, 0x74, 0x6C);

                    p.SwitchTrackOff = Color.FromArgb(132, 96, 96, 108);
                    p.SwitchTrackOffHover = Color.FromArgb(168, 112, 112, 126);
                    p.SegmentedTrackBg = Color.FromArgb(118, 18, 18, 24);
                    p.SegmentedTrackBorder = Color.FromArgb(38, 255, 255, 255);
                    p.SegmentedThumbBg = Color.FromArgb(168, 62, 62, 72);
                    p.SegmentedThumbBorder = Color.FromArgb(74, 255, 255, 255);
                    p.SegmentedThumbShadow = Color.FromArgb(72, 0, 0, 0);

                    p.RingTrack = Color.FromArgb(44, 255, 255, 255);
                    p.BadgeActiveBg = Color.FromArgb(72, 0x30, 0xD1, 0x58);
                    p.BadgeActiveBorder = Color.FromArgb(118, 0x30, 0xD1, 0x58);
                    p.BadgeNeutralBg = Color.FromArgb(40, 255, 255, 255);
                    p.BadgeSwitchBg = Color.FromArgb(88, 0x0A, 0x84, 0xFF);
                    p.PointerGlowColor = Color.FromArgb(36, 255, 255, 255);
                    p.RippleColor = Color.FromArgb(90, 255, 255, 255);
                }
                else // True Apple Liquid Glass Dark (crystal clear, curved refractive lens + Fresnel rim!)
                {
                    p.WindowBorder = Color.FromArgb(120, 255, 255, 255);
                    p.ControlStripBg = Color.FromArgb(64, 14, 16, 24);
                    p.ControlStripBorder = Color.FromArgb(68, 255, 255, 255);
                    p.ControlStripTopHighlight = Color.FromArgb(175, 255, 255, 255);

                    p.CardBg = Color.FromArgb(92, 14, 16, 22);
                    p.CardBgActive = Color.FromArgb(104, 12, 22, 22);
                    p.CardBgHover = Color.FromArgb(124, 26, 30, 42);
                    p.CardBgPressed = Color.FromArgb(126, 12, 14, 20);
                    p.CardBorder = Color.FromArgb(58, 255, 255, 255);
                    p.CardBorderTop = Color.FromArgb(170, 255, 255, 255);
                    p.CardBorderActive = Color.FromArgb(185, 0x56, 0xF0, 0x80);
                    p.CardBorderActiveBottom = Color.FromArgb(72, 0x30, 0xD1, 0x58);
                    p.CardInnerSheen = Color.FromArgb(46, 255, 255, 255);
                    p.Hairline = Color.FromArgb(42, 255, 255, 255);

                    p.PillBg = Color.FromArgb(72, 30, 34, 46);
                    p.PillBgHover = Color.FromArgb(108, 48, 54, 72);
                    p.PillBgPressed = Color.FromArgb(124, 62, 70, 92);
                    p.PillBorder = Color.FromArgb(62, 255, 255, 255);
                    p.PillBorderTop = Color.FromArgb(195, 255, 255, 255);
                    p.PillBorderHover = Color.FromArgb(225, 255, 255, 255);

                    p.AccentPillBg = Color.FromArgb(102, 14, 62, 122);
                    p.AccentPillBgHover = Color.FromArgb(136, 22, 84, 158);
                    p.AccentPillBgPressed = Color.FromArgb(158, 34, 106, 192);
                    p.AccentPillBorder = Color.FromArgb(135, 0x58, 0xB4, 0xFF);
                    p.AccentPillBorderTop = Color.FromArgb(228, 0xC4, 0xE6, 0xFF);
                    p.AccentPillText = Color.FromArgb(0x98, 0xD4, 0xFF);

                    p.DangerBg = Color.FromArgb(64, 20, 22, 30);
                    p.DangerBgHover = Color.FromArgb(122, 92, 24, 32);
                    p.DangerBgPressed = Color.FromArgb(148, 118, 30, 40);
                    p.DangerBorder = Color.FromArgb(58, 255, 255, 255);
                    p.DangerBorderHover = Color.FromArgb(185, 0xFF, 0x7A, 0x72);
                    p.DangerText = p.LabelSecondary;
                    p.DangerTextHover = Color.FromArgb(0xFF, 0x86, 0x7E);

                    p.SwitchTrackOff = Color.FromArgb(95, 120, 126, 142);
                    p.SwitchTrackOffHover = Color.FromArgb(132, 140, 148, 166);
                    p.SegmentedTrackBg = Color.FromArgb(66, 12, 14, 22);
                    p.SegmentedTrackBorder = Color.FromArgb(88, 255, 255, 255);
                    p.SegmentedThumbBg = Color.FromArgb(118, 72, 78, 96);
                    p.SegmentedThumbBorder = Color.FromArgb(205, 255, 255, 255);
                    p.SegmentedThumbShadow = Color.FromArgb(90, 0, 0, 0);

                    p.RingTrack = Color.FromArgb(62, 255, 255, 255);
                    p.BadgeActiveBg = Color.FromArgb(84, 0x30, 0xD1, 0x58);
                    p.BadgeActiveBorder = Color.FromArgb(175, 0x62, 0xF0, 0x88);
                    p.BadgeNeutralBg = Color.FromArgb(58, 255, 255, 255);
                    p.BadgeSwitchBg = Color.FromArgb(104, 0x0A, 0x84, 0xFF);
                }
            }
            else // Light Theme
            {
                p.LabelPrimary = Color.FromArgb(0x16, 0x16, 0x18);
                p.LabelSecondary = Color.FromArgb(0x32, 0x32, 0x38);
                p.LabelTertiary = Color.FromArgb(0x52, 0x52, 0x5C);
                p.LabelQuaternary = Color.FromArgb(0x82, 0x82, 0x8C);

                p.SystemBlue = Color.FromArgb(0x00, 0x71, 0xEC);
                p.SystemBlueLight = Color.FromArgb(0x00, 0x5E, 0xC8);
                p.SystemGreen = Color.FromArgb(0x1E, 0x82, 0x38);
                p.SystemOrange = Color.FromArgb(0xD2, 0x6C, 0x00);
                p.SystemRed = Color.FromArgb(0xD7, 0x00, 0x15);
                p.SystemCyan = Color.FromArgb(0x00, 0x82, 0xC6);
                p.SystemAmberSoft = Color.FromArgb(0xBD, 0x6C, 0x20);

                p.WindowBg = Color.FromArgb(0xF2, 0xF2, 0xF7);
                p.WindowTopGlow = Color.FromArgb(0xFA, 0xFA, 0xFD);
                p.SwitchTrackOn = p.SystemBlue;
                p.SwitchThumb = Color.FromArgb(0xFF, 0xFF, 0xFF);
                p.SwitchThumbShadow = Color.FromArgb(46, 0, 0, 0);
                p.ActiveDotGlow = Color.FromArgb(54, 0x1E, 0x82, 0x38);
                p.EmblemBgTop = Color.FromArgb(230, 0xFF, 0xFF, 0xFF);
                p.EmblemBgBottom = Color.FromArgb(205, 0xE6, 0xE8, 0xF2);
                p.EmblemRim = Color.FromArgb(52, 0, 0, 0);

                p.MenuBg = Color.FromArgb(0xFA, 0xFA, 0xFC);
                p.MenuHover = Color.FromArgb(0xE8, 0xE8, 0xF0);
                p.MenuBorder = Color.FromArgb(0xD2, 0xD2, 0xDA);
                p.MenuText = p.LabelPrimary;

                p.SpecularCornerLight = Color.FromArgb(245, 255, 255, 255);
                p.SpecularBounceLight = Color.FromArgb(145, 200, 232, 255);
                p.PointerGlowColor = Color.FromArgb(128, 255, 255, 255);
                p.RippleColor = Color.FromArgb(175, 255, 255, 255);

                if (material == BackdropMaterial.Opaque)
                {
                    p.WindowBorder = Color.FromArgb(0xCE, 0xCE, 0xD6);
                    p.ControlStripBg = Color.FromArgb(0xE6, 0xE6, 0xED);
                    p.ControlStripBorder = Color.FromArgb(0xD4, 0xD4, 0xDC);
                    p.ControlStripTopHighlight = Color.FromArgb(0xF6, 0xF6, 0xFA);

                    p.CardBg = Color.FromArgb(0xFF, 0xFF, 0xFF);
                    p.CardBgActive = Color.FromArgb(0xFA, 0xFF, 0xFB);
                    p.CardBgHover = Color.FromArgb(0xF5, 0xF6, 0xFA);
                    p.CardBgPressed = Color.FromArgb(0xEB, 0xEC, 0xF2);
                    p.CardBorder = Color.FromArgb(0xDB, 0xDB, 0xE2);
                    p.CardBorderTop = Color.FromArgb(0xEC, 0xEC, 0xF2);
                    p.CardBorderActive = Color.FromArgb(0x8E, 0xD4, 0xA2);
                    p.CardBorderActiveBottom = Color.FromArgb(0xB8, 0xE0, 0xC2);
                    p.CardInnerSheen = Color.FromArgb(0, 255, 255, 255);
                    p.Hairline = Color.FromArgb(22, 0, 0, 0);

                    p.PillBg = Color.FromArgb(0xFF, 0xFF, 0xFF);
                    p.PillBgHover = Color.FromArgb(0xF1, 0xF2, 0xF7);
                    p.PillBgPressed = Color.FromArgb(0xE4, 0xE5, 0xEC);
                    p.PillBorder = Color.FromArgb(0xD1, 0xD1, 0xDA);
                    p.PillBorderTop = Color.FromArgb(0xE4, 0xE4, 0xEC);
                    p.PillBorderHover = Color.FromArgb(0xB8, 0xB8, 0xC4);

                    p.AccentPillBg = Color.FromArgb(0xE6, 0xF1, 0xFF);
                    p.AccentPillBgHover = Color.FromArgb(0xD6, 0xE8, 0xFF);
                    p.AccentPillBgPressed = Color.FromArgb(0xC6, 0xDF, 0xFF);
                    p.AccentPillBorder = Color.FromArgb(0x9A, 0xC5, 0xF8);
                    p.AccentPillBorderTop = Color.FromArgb(0xBC, 0xDA, 0xFC);
                    p.AccentPillText = Color.FromArgb(0x00, 0x5D, 0xC7);

                    p.DangerBg = Color.FromArgb(0xF6, 0xF6, 0xFA);
                    p.DangerBgHover = Color.FromArgb(0xFD, 0xEA, 0xEC);
                    p.DangerBgPressed = Color.FromArgb(0xF8, 0xD8, 0xDC);
                    p.DangerBorder = Color.FromArgb(0xD8, 0xD8, 0xE0);
                    p.DangerBorderHover = Color.FromArgb(0xEA, 0xA8, 0xAE);
                    p.DangerText = p.LabelTertiary;
                    p.DangerTextHover = Color.FromArgb(0xC9, 0x1A, 0x28);

                    p.SwitchTrackOff = Color.FromArgb(0xCE, 0xCE, 0xD6);
                    p.SwitchTrackOffHover = Color.FromArgb(0xBF, 0xBF, 0xC8);
                    p.SegmentedTrackBg = Color.FromArgb(0xE3, 0xE3, 0xEA);
                    p.SegmentedTrackBorder = Color.FromArgb(0xD0, 0xD0, 0xDA);
                    p.SegmentedThumbBg = Color.FromArgb(0xFF, 0xFF, 0xFF);
                    p.SegmentedThumbBorder = Color.FromArgb(0xD6, 0xD6, 0xDE);
                    p.SegmentedThumbShadow = Color.FromArgb(32, 0, 0, 0);

                    p.RingTrack = Color.FromArgb(0xE4, 0xE4, 0xEC);
                    p.BadgeActiveBg = Color.FromArgb(0xE6, 0xF7, 0xEA);
                    p.BadgeActiveBorder = Color.FromArgb(0x9E, 0xDC, 0xAE);
                    p.BadgeNeutralBg = Color.FromArgb(0xEC, 0xEC, 0xF2);
                    p.BadgeSwitchBg = Color.FromArgb(0xE6, 0xF1, 0xFF);
                    p.PointerGlowColor = Color.FromArgb(30, 0, 0, 0);
                    p.RippleColor = Color.FromArgb(46, 0, 113, 236);
                }
                else if (material == BackdropMaterial.Frosted)
                {
                    p.WindowBorder = Color.FromArgb(48, 0, 0, 0);
                    p.ControlStripBg = Color.FromArgb(156, 255, 255, 255);
                    p.ControlStripBorder = Color.FromArgb(28, 0, 0, 0);
                    p.ControlStripTopHighlight = Color.FromArgb(208, 255, 255, 255);

                    p.CardBg = Color.FromArgb(196, 255, 255, 255);
                    p.CardBgActive = Color.FromArgb(208, 248, 255, 250);
                    p.CardBgHover = Color.FromArgb(222, 255, 255, 255);
                    p.CardBgPressed = Color.FromArgb(212, 238, 240, 246);
                    p.CardBorder = Color.FromArgb(28, 0, 0, 0);
                    p.CardBorderTop = Color.FromArgb(230, 255, 255, 255);
                    p.CardBorderActive = Color.FromArgb(118, 0x1E, 0x82, 0x38);
                    p.CardBorderActiveBottom = Color.FromArgb(58, 0x1E, 0x82, 0x38);
                    p.CardInnerSheen = Color.FromArgb(42, 255, 255, 255);
                    p.Hairline = Color.FromArgb(24, 0, 0, 0);

                    p.PillBg = Color.FromArgb(186, 255, 255, 255);
                    p.PillBgHover = Color.FromArgb(228, 255, 255, 255);
                    p.PillBgPressed = Color.FromArgb(204, 232, 234, 242);
                    p.PillBorder = Color.FromArgb(32, 0, 0, 0);
                    p.PillBorderTop = Color.FromArgb(235, 255, 255, 255);
                    p.PillBorderHover = Color.FromArgb(54, 0, 0, 0);

                    p.AccentPillBg = Color.FromArgb(184, 224, 239, 255);
                    p.AccentPillBgHover = Color.FromArgb(218, 208, 231, 255);
                    p.AccentPillBgPressed = Color.FromArgb(220, 192, 222, 255);
                    p.AccentPillBorder = Color.FromArgb(110, 0x00, 0x71, 0xEC);
                    p.AccentPillBorderTop = Color.FromArgb(225, 255, 255, 255);
                    p.AccentPillText = Color.FromArgb(0x00, 0x57, 0xBC);

                    p.DangerBg = Color.FromArgb(158, 252, 252, 255);
                    p.DangerBgHover = Color.FromArgb(206, 255, 232, 234);
                    p.DangerBgPressed = Color.FromArgb(218, 250, 214, 218);
                    p.DangerBorder = Color.FromArgb(28, 0, 0, 0);
                    p.DangerBorderHover = Color.FromArgb(115, 0xD7, 0x00, 0x15);
                    p.DangerText = p.LabelTertiary;
                    p.DangerTextHover = Color.FromArgb(0xC6, 0x14, 0x24);

                    p.SwitchTrackOff = Color.FromArgb(115, 120, 120, 130);
                    p.SwitchTrackOffHover = Color.FromArgb(145, 110, 110, 122);
                    p.SegmentedTrackBg = Color.FromArgb(52, 118, 118, 128);
                    p.SegmentedTrackBorder = Color.FromArgb(28, 0, 0, 0);
                    p.SegmentedThumbBg = Color.FromArgb(232, 255, 255, 255);
                    p.SegmentedThumbBorder = Color.FromArgb(245, 255, 255, 255);
                    p.SegmentedThumbShadow = Color.FromArgb(36, 0, 0, 0);

                    p.RingTrack = Color.FromArgb(34, 0, 0, 0);
                    p.BadgeActiveBg = Color.FromArgb(54, 0x1E, 0x82, 0x38);
                    p.BadgeActiveBorder = Color.FromArgb(105, 0x1E, 0x82, 0x38);
                    p.BadgeNeutralBg = Color.FromArgb(26, 0, 0, 0);
                    p.BadgeSwitchBg = Color.FromArgb(56, 0x00, 0x71, 0xEC);
                    p.PointerGlowColor = Color.FromArgb(72, 255, 255, 255);
                    p.RippleColor = Color.FromArgb(74, 0, 113, 236);
                }
                else // True Apple Liquid Glass Light (clear optical glass + specular droplets!)
                {
                    p.WindowBorder = Color.FromArgb(76, 0, 0, 0);
                    p.ControlStripBg = Color.FromArgb(104, 255, 255, 255);
                    p.ControlStripBorder = Color.FromArgb(44, 0, 0, 0);
                    p.ControlStripTopHighlight = Color.FromArgb(252, 255, 255, 255);

                    p.CardBg = Color.FromArgb(136, 255, 255, 255);
                    p.CardBgActive = Color.FromArgb(152, 244, 255, 248);
                    p.CardBgHover = Color.FromArgb(174, 255, 255, 255);
                    p.CardBgPressed = Color.FromArgb(182, 232, 238, 248);
                    p.CardBorder = Color.FromArgb(46, 0, 0, 0);
                    p.CardBorderTop = Color.FromArgb(255, 255, 255, 255);
                    p.CardBorderActive = Color.FromArgb(155, 0x1E, 0x82, 0x38);
                    p.CardBorderActiveBottom = Color.FromArgb(78, 0x1E, 0x82, 0x38);
                    p.CardInnerSheen = Color.FromArgb(115, 255, 255, 255);
                    p.Hairline = Color.FromArgb(32, 0, 0, 0);

                    p.PillBg = Color.FromArgb(126, 255, 255, 255);
                    p.PillBgHover = Color.FromArgb(182, 255, 255, 255);
                    p.PillBgPressed = Color.FromArgb(215, 238, 244, 255);
                    p.PillBorder = Color.FromArgb(52, 0, 0, 0);
                    p.PillBorderTop = Color.FromArgb(255, 255, 255, 255);
                    p.PillBorderHover = Color.FromArgb(78, 0, 0, 0);

                    p.AccentPillBg = Color.FromArgb(138, 206, 232, 255);
                    p.AccentPillBgHover = Color.FromArgb(184, 190, 224, 255);
                    p.AccentPillBgPressed = Color.FromArgb(212, 174, 214, 255);
                    p.AccentPillBorder = Color.FromArgb(145, 0x00, 0x71, 0xEC);
                    p.AccentPillBorderTop = Color.FromArgb(255, 255, 255, 255);
                    p.AccentPillText = Color.FromArgb(0x00, 0x4E, 0xB0);

                    p.DangerBg = Color.FromArgb(108, 252, 252, 255);
                    p.DangerBgHover = Color.FromArgb(180, 255, 224, 228);
                    p.DangerBgPressed = Color.FromArgb(204, 250, 204, 210);
                    p.DangerBorder = Color.FromArgb(44, 0, 0, 0);
                    p.DangerBorderHover = Color.FromArgb(145, 0xD7, 0x00, 0x15);
                    p.DangerText = p.LabelSecondary;
                    p.DangerTextHover = Color.FromArgb(0xC2, 0x10, 0x20);

                    p.SwitchTrackOff = Color.FromArgb(128, 114, 120, 134);
                    p.SwitchTrackOffHover = Color.FromArgb(158, 104, 110, 126);
                    p.SegmentedTrackBg = Color.FromArgb(62, 102, 110, 128);
                    p.SegmentedTrackBorder = Color.FromArgb(46, 0, 0, 0);
                    p.SegmentedThumbBg = Color.FromArgb(210, 255, 255, 255);
                    p.SegmentedThumbBorder = Color.FromArgb(255, 255, 255, 255);
                    p.SegmentedThumbShadow = Color.FromArgb(46, 0, 0, 0);

                    p.RingTrack = Color.FromArgb(44, 0, 0, 0);
                    p.BadgeActiveBg = Color.FromArgb(66, 0x1E, 0x82, 0x38);
                    p.BadgeActiveBorder = Color.FromArgb(135, 0x1E, 0x82, 0x38);
                    p.BadgeNeutralBg = Color.FromArgb(34, 0, 0, 0);
                    p.BadgeSwitchBg = Color.FromArgb(66, 0x00, 0x71, 0xEC);
                }
            }
            return p;
        }
    }

    // Optical Backdrop Engine:
    // - Liquid Glass: crystal-clear low-blur optical glass + rounded-rect SDF dome Snell refraction
    //   + RGB prismatic chromatic edge dispersion + Fresnel corner-weighted specular rim!
    // - Frosted Glass: heavy creamy 3-pass Gaussian blur (~26px) + fine-grain acrylic texture.
    // - Opaque: solid Apple Dark / Light surface.
    internal static class AppleBackdropRenderer
    {
        internal static Bitmap CaptureScreenRegion(Rectangle screenRect)
        {
            if (screenRect.Width <= 0 || screenRect.Height <= 0)
                return null;
            try
            {
                var bmp = new Bitmap(screenRect.Width, screenRect.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(screenRect.Location, Point.Empty, screenRect.Size, CopyPixelOperation.SourceCopy);
                }
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        // Rich multi-shape wallpaper so optical refraction & chromatic bending are vividly testable in preview mode
        internal static Bitmap CreateSyntheticPreviewBackground(int width, int height, bool dark)
        {
            var bmp = new Bitmap(Math.Max(1, width), Math.Max(1, height), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var baseGrad = new LinearGradientBrush(new Rectangle(0, 0, width, height),
                    dark ? Color.FromArgb(0x0E, 0x12, 0x24) : Color.FromArgb(0xCC, 0xE0, 0xFC),
                    dark ? Color.FromArgb(0x1C, 0x0E, 0x22) : Color.FromArgb(0xF9, 0xDC, 0xEA), 38f))
                {
                    g.FillRectangle(baseGrad, 0, 0, width, height);
                }
                DrawBlob(g, width * 0.14f, height * 0.16f, width * 0.42f, dark ? Color.FromArgb(225, 0x0A, 0x84, 0xFF) : Color.FromArgb(195, 0x24, 0x96, 0xFF));
                DrawBlob(g, width * 0.88f, height * 0.22f, width * 0.40f, dark ? Color.FromArgb(215, 0xBF, 0x5A, 0xF2) : Color.FromArgb(185, 0xD8, 0x6A, 0xFF));
                DrawBlob(g, width * 0.60f, height * 0.86f, width * 0.44f, dark ? Color.FromArgb(200, 0x30, 0xD1, 0x58) : Color.FromArgb(175, 0x3E, 0xD4, 0x7A));
                DrawBlob(g, width * 0.18f, height * 0.88f, width * 0.34f, dark ? Color.FromArgb(185, 0xFF, 0x9F, 0x0A) : Color.FromArgb(175, 0xFF, 0xAA, 0x32));

                // Crisp diagonal translucent wallpaper ribbons so liquid glass edge bending is immediately unmistakable
                using (var ribbonPen = new Pen(dark ? Color.FromArgb(95, 255, 255, 255) : Color.FromArgb(135, 255, 255, 255), 14f))
                {
                    g.DrawBezier(ribbonPen, -20, height * 0.72f, width * 0.28f, height * 0.18f, width * 0.68f, height * 0.84f, width + 20, height * 0.24f);
                }
                using (var ribbonPen2 = new Pen(dark ? Color.FromArgb(80, 100, 210, 255) : Color.FromArgb(110, 0, 122, 255), 8f))
                {
                    g.DrawBezier(ribbonPen2, -20, height * 0.24f, width * 0.35f, height * 0.78f, width * 0.72f, height * 0.10f, width + 20, height * 0.76f);
                }
            }
            return bmp;
        }

        private static void DrawBlob(Graphics g, float cx, float cy, float radius, Color centerColor)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - radius, cy - radius, radius * 2f, radius * 2f);
                using (var pgb = new PathGradientBrush(path))
                {
                    pgb.CenterColor = centerColor;
                    pgb.SurroundColors = new[] { Color.FromArgb(0, centerColor) };
                    g.FillEllipse(pgb, cx - radius, cy - radius, radius * 2f, radius * 2f);
                }
            }
        }

        internal static Bitmap RenderBackdrop(Bitmap screenBehind, int width, int height, BackdropMaterial material, ThemeAppearance theme)
        {
            width = Math.Max(2, width);
            height = Math.Max(2, height);
            var palette = ApplePalette.Create(material, theme);
            var output = new Bitmap(width, height, PixelFormat.Format32bppArgb);

            if (material == BackdropMaterial.Opaque || screenBehind == null)
            {
                using (var g = Graphics.FromImage(output))
                {
                    g.Clear(palette.WindowBg);
                    using (var topGrad = new LinearGradientBrush(new Rectangle(0, 0, width, Math.Min(height, 72)),
                        palette.WindowTopGlow, palette.WindowBg, 90f))
                    {
                        g.FillRectangle(topGrad, 0, 0, width, Math.Min(height, 72));
                    }
                }
                return output;
            }

            bool dark = theme == ThemeAppearance.Dark;
            if (material == BackdropMaterial.Frosted)
            {
                // Heavy creamy Gaussian frost (~26px equivalent blur + fine grain)
                int sw = Math.Max(2, width / 2);
                int sh = Math.Max(2, height / 2);
                byte[] smallBytes;
                using (var small = new Bitmap(sw, sh, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = InterpolationMode.Bilinear;
                        g.DrawImage(screenBehind, new Rectangle(0, 0, sw, sh), new Rectangle(0, 0, screenBehind.Width, screenBehind.Height), GraphicsUnit.Pixel);
                    }
                    smallBytes = ExtractBgra(small);
                }
                BoxBlurBgra(smallBytes, sw, sh, 13, 3);
                ApplyVibrancyAndTint(smallBytes, sw, sh, 1.25f,
                    dark ? (byte)20 : (byte)245,
                    dark ? (byte)20 : (byte)246,
                    dark ? (byte)25 : (byte)250,
                    dark ? 0.67f : 0.74f,
                    dark ? 3 : 2);
                using (var processed = FromBgra(smallBytes, sw, sh))
                using (var g = Graphics.FromImage(output))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(processed, new Rectangle(0, 0, width, height), new Rectangle(0, 0, sw, sh), GraphicsUnit.Pixel);
                    using (var veil = new LinearGradientBrush(new Rectangle(0, 0, width, height),
                        dark ? Color.FromArgb(16, 255, 255, 255) : Color.FromArgb(44, 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255), 90f))
                    {
                        g.FillRectangle(veil, 0, 0, width, height);
                    }
                }
                return output;
            }

            // === TRUE APPLE LIQUID GLASS PIPELINE ===
            // Full-resolution crystal optical refraction (minimal 2px softening — NOT muddy Gaussian blur!),
            // rounded-rect SDF meniscus lens displacement, prismatic RGB chromatic dispersion at curved bevel,
            // and angle-dependent Fresnel specular rim lighting!
            int lw = Math.Max(2, (int)Math.Round(width * 0.75));
            int lh = Math.Max(2, (int)Math.Round(height * 0.75));
            byte[] srcBytes;
            using (var working = new Bitmap(lw, lh, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(working))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(screenBehind, new Rectangle(0, 0, lw, lh), new Rectangle(0, 0, screenBehind.Width, screenBehind.Height), GraphicsUnit.Pixel);
                }
                srcBytes = ExtractBgra(working);
            }

            // Very light 2px crystal optical softening (keeps shapes & colors recognizable, completely unlike Frosted!)
            BoxBlurBgra(srcBytes, lw, lh, 2, 2);

            // True Rounded-Rect SDF Dome Refraction + Prismatic Chromatic Dispersion + Specular Caustics
            byte[] refracted = ApplyAppleLiquidGlassShader(srcBytes, lw, lh, dark);

            using (var processed = FromBgra(refracted, lw, lh))
            using (var g = Graphics.FromImage(output))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(processed, new Rectangle(0, 0, width, height), new Rectangle(0, 0, lw, lh), GraphicsUnit.Pixel);

                // Subtle diagonal liquid sheen + curved top-left/bottom-right corner specular light-catch
                using (var sheen = new LinearGradientBrush(new Point(0, 0), new Point(width, height),
                    dark ? Color.FromArgb(42, 255, 255, 255) : Color.FromArgb(135, 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255)))
                {
                    var blend = new Blend();
                    blend.Positions = new[] { 0f, 0.22f, 0.58f, 1f };
                    blend.Factors = new[] { 0f, 0.72f, 0.96f, 1f };
                    sheen.Blend = blend;
                    g.FillRectangle(sheen, 0, 0, width, height);
                }
                // Corner-weighted Fresnel outer rim highlights (bright at top-left & bottom-right like Apple Liquid Glass)
                DrawCornerFresnelRim(g, new RectangleF(1f, 1f, width - 3f, height - 3f), 11f, palette.SpecularCornerLight, palette.SpecularBounceLight, 1.5f);
            }
            return output;
        }

        // True per-pixel SDF liquid meniscus optical refraction + chromatic dispersion + Fresnel edge glow
        private static byte[] ApplyAppleLiquidGlassShader(byte[] src, int w, int h, bool dark)
        {
            var dst = new byte[src.Length];
            int stride = w * 4;
            float halfW = w * 0.5f;
            float halfH = h * 0.5f;
            float cornerR = Math.Min(16f, Math.Min(halfW, halfH) * 0.25f);
            float boxX = halfW - cornerR;
            float boxY = halfH - cornerR;
            float rimBand = Math.Max(14f, Math.Min(w, h) * 0.085f);
            float maxDisp = rimBand * 0.72f;

            float sat = dark ? 1.82f : 1.72f;
            float tintA = dark ? 0.28f : 0.34f;
            float invTint = 1f - tintA;
            float tr = (dark ? 12f : 244f) * tintA;
            float tg = (dark ? 15f : 248f) * tintA;
            float tb = (dark ? 22f : 255f) * tintA;

            for (int y = 0; y < h; y++)
            {
                float py = y - halfH;
                float ay = Math.Abs(py) - boxY;
                int rowOut = y * stride;
                for (int x = 0; x < w; x++)
                {
                    float px = x - halfW;
                    float ax = Math.Abs(px) - boxX;

                    // Signed distance inside rounded rectangle (negative inside, 0 at border)
                    float qx = ax > 0f ? ax : 0f;
                    float qy = ay > 0f ? ay : 0f;
                    float outside = (float)Math.Sqrt(qx * qx + qy * qy);
                    float inside = Math.Min(Math.Max(ax, ay), 0f);
                    float sd = outside + inside - cornerR;
                    float distFromEdge = -sd; // >= 0 inside

                    float sampleRx = x, sampleRy = y;
                    float sampleGx = x, sampleGy = y;
                    float sampleBx = x, sampleBy = y;
                    float fresnelBoost = 0f;
                    float causticTintR = 0f, causticTintB = 0f;

                    if (distFromEdge < rimBand)
                    {
                        float u = Math.Max(0f, Math.Min(1f, 1f - distFromEdge / rimBand)); // 0 at inner edge, 1 at rim
                        // Curved meniscus slope (smooth quartic steepening right at glass rim)
                        float slope = u * u * (1.25f + 0.75f * u);

                        // Outward normal of rounded rect SDF
                        float nx, ny;
                        if (ax > 0f && ay > 0f)
                        {
                            float len = outside > 0.0001f ? outside : 1f;
                            nx = (px >= 0f ? qx : -qx) / len;
                            ny = (py >= 0f ? qy : -qy) / len;
                        }
                        else if (ax > ay)
                        {
                            nx = px >= 0f ? 1f : -1f;
                            ny = 0f;
                        }
                        else
                        {
                            nx = 0f;
                            ny = py >= 0f ? 1f : -1f;
                        }

                        // Refract inward (convex sapphire glass magnifying edge) + subtle center-pull
                        float disp = slope * maxDisp;
                        float dx = -nx * disp;
                        float dy = -ny * disp;

                        // Prismatic RGB chromatic dispersion along curved bezel!
                        sampleRx = x + dx * 1.24f;
                        sampleRy = y + dy * 1.24f;
                        sampleGx = x + dx;
                        sampleGy = y + dy;
                        sampleBx = x + dx * 0.76f;
                        sampleBy = y + dy * 0.76f;

                        // Directional Fresnel light catch from top-left (-0.64, -0.77) & bottom-right bounce (+0.58, +0.81)
                        float keyDot = Math.Max(0f, -(nx * 0.64f + ny * 0.77f));
                        float bounceDot = Math.Max(0f, nx * 0.58f + ny * 0.81f);
                        float rimPow = u * u * u;
                        fresnelBoost = rimPow * (keyDot * (dark ? 86f : 112f) + bounceDot * (dark ? 42f : 60f) + (dark ? 16f : 22f));
                        causticTintR = rimPow * keyDot * 10f;
                        causticTintB = rimPow * bounceDot * 16f;
                    }
                    else
                    {
                        // Subtle gentle convex dome magnification in the crystal center (~3.5% lens swell)
                        sampleGx = halfW + px * 0.965f;
                        sampleGy = halfH + py * 0.965f;
                        sampleRx = sampleGx; sampleRy = sampleGy;
                        sampleBx = sampleGx; sampleBy = sampleGy;
                    }

                    float b = SampleChannelBilinear(src, w, h, stride, sampleBx, sampleBy, 0);
                    float g = SampleChannelBilinear(src, w, h, stride, sampleGx, sampleGy, 1);
                    float r = SampleChannelBilinear(src, w, h, stride, sampleRx, sampleRy, 2);

                    // High-vibrancy optical boost
                    float luma = 0.299f * r + 0.587f * g + 0.114f * b;
                    r = luma + (r - luma) * sat;
                    g = luma + (g - luma) * sat;
                    b = luma + (b - luma) * sat;

                    // Light crystal tint + Fresnel specular caustic highlight
                    r = r * invTint + tr + fresnelBoost + causticTintR;
                    g = g * invTint + tg + fresnelBoost;
                    b = b * invTint + tb + fresnelBoost + causticTintB;

                    int di = rowOut + x * 4;
                    dst[di] = ClampByte(b);
                    dst[di + 1] = ClampByte(g);
                    dst[di + 2] = ClampByte(r);
                    dst[di + 3] = 255;
                }
            }
            return dst;
        }

        private static float SampleChannelBilinear(byte[] src, int w, int h, int stride, float fx, float fy, int ch)
        {
            if (fx < 0f) fx = 0f;
            else if (fx > w - 1.001f) fx = w - 1.001f;
            if (fy < 0f) fy = 0f;
            else if (fy > h - 1.001f) fy = h - 1.001f;
            int x0 = (int)fx;
            int y0 = (int)fy;
            int x1 = x0 + 1;
            int y1 = y0 + 1;
            float tx = fx - x0;
            float ty = fy - y0;
            int i00 = y0 * stride + x0 * 4 + ch;
            int i10 = y0 * stride + x1 * 4 + ch;
            int i01 = y1 * stride + x0 * 4 + ch;
            int i11 = y1 * stride + x1 * 4 + ch;
            float top = src[i00] + (src[i10] - src[i00]) * tx;
            float bot = src[i01] + (src[i11] - src[i01]) * tx;
            return top + (bot - top) * ty;
        }

        internal static void DrawCornerFresnelRim(Graphics g, RectangleF rect, float radius, Color topLeftLight, Color bottomRightBounce, float strokeWidth)
        {
            if (rect.Width <= 2f || rect.Height <= 2f)
                return;
            using (var path = AppleTheme.RoundedRect(rect, radius))
            using (var brush = new LinearGradientBrush(rect, topLeftLight, bottomRightBounce, 42f))
            {
                var cb = new ColorBlend();
                cb.Positions = new[] { 0f, 0.24f, 0.50f, 0.78f, 1f };
                cb.Colors = new[]
                {
                    topLeftLight,
                    Color.FromArgb(topLeftLight.A / 4, topLeftLight),
                    Color.FromArgb(14, topLeftLight),
                    Color.FromArgb(bottomRightBounce.A / 3, bottomRightBounce),
                    bottomRightBounce
                };
                brush.InterpolationColors = cb;
                using (var pen = new Pen(brush, strokeWidth))
                    g.DrawPath(pen, path);
            }
        }

        private static byte[] ExtractBgra(Bitmap bmp)
        {
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var bytes = new byte[data.Stride * bmp.Height];
                Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
                return bytes;
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        private static Bitmap FromBgra(byte[] bytes, int width, int height)
        {
            var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, width, height);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                Marshal.Copy(bytes, 0, data.Scan0, Math.Min(bytes.Length, data.Stride * height));
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            return bmp;
        }

        private static void BoxBlurBgra(byte[] src, int w, int h, int radius, int passes)
        {
            if (radius < 1 || w < 2 || h < 2)
                return;
            var tmp = new byte[src.Length];
            int stride = w * 4;
            for (int pass = 0; pass < passes; pass++)
            {
                int win = radius * 2 + 1;
                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    int sumB = 0, sumG = 0, sumR = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int cx = k < 0 ? 0 : (k >= w ? w - 1 : k);
                        int idx = row + cx * 4;
                        sumB += src[idx];
                        sumG += src[idx + 1];
                        sumR += src[idx + 2];
                    }
                    for (int x = 0; x < w; x++)
                    {
                        int dst = row + x * 4;
                        tmp[dst] = (byte)(sumB / win);
                        tmp[dst + 1] = (byte)(sumG / win);
                        tmp[dst + 2] = (byte)(sumR / win);
                        tmp[dst + 3] = 255;

                        int remX = x - radius;
                        if (remX < 0) remX = 0;
                        int addX = x + radius + 1;
                        if (addX >= w) addX = w - 1;
                        int remIdx = row + remX * 4;
                        int addIdx = row + addX * 4;
                        sumB += src[addIdx] - src[remIdx];
                        sumG += src[addIdx + 1] - src[remIdx + 1];
                        sumR += src[addIdx + 2] - src[remIdx + 2];
                    }
                }
                for (int x = 0; x < w; x++)
                {
                    int col = x * 4;
                    int sumB = 0, sumG = 0, sumR = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int cy = k < 0 ? 0 : (k >= h ? h - 1 : k);
                        int idx = cy * stride + col;
                        sumB += tmp[idx];
                        sumG += tmp[idx + 1];
                        sumR += tmp[idx + 2];
                    }
                    for (int y = 0; y < h; y++)
                    {
                        int dst = y * stride + col;
                        src[dst] = (byte)(sumB / win);
                        src[dst + 1] = (byte)(sumG / win);
                        src[dst + 2] = (byte)(sumR / win);
                        src[dst + 3] = 255;

                        int remY = y - radius;
                        if (remY < 0) remY = 0;
                        int addY = y + radius + 1;
                        if (addY >= h) addY = h - 1;
                        int remIdx = remY * stride + col;
                        int addIdx = addY * stride + col;
                        sumB += tmp[addIdx] - tmp[remIdx];
                        sumG += tmp[addIdx + 1] - tmp[remIdx + 1];
                        sumR += tmp[addIdx + 2] - tmp[remIdx + 2];
                    }
                }
            }
        }

        private static void ApplyVibrancyAndTint(byte[] buf, int w, int h, float saturation, byte tintR, byte tintG, byte tintB, float tintAlpha, int noiseAmp)
        {
            float invAlpha = 1f - tintAlpha;
            float tr = tintR * tintAlpha;
            float tg = tintG * tintAlpha;
            float tb = tintB * tintAlpha;
            int stride = w * 4;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x * 4;
                    float b = buf[i];
                    float g = buf[i + 1];
                    float r = buf[i + 2];

                    float luma = 0.299f * r + 0.587f * g + 0.114f * b;
                    r = luma + (r - luma) * saturation;
                    g = luma + (g - luma) * saturation;
                    b = luma + (b - luma) * saturation;

                    r = r * invAlpha + tr;
                    g = g * invAlpha + tg;
                    b = b * invAlpha + tb;

                    if (noiseAmp > 0)
                    {
                        int hash = unchecked((x * 374761393 + y * 668265263) ^ (x * y * 1274126177));
                        int n = ((hash >> 16) & 7) - 3;
                        float delta = n * (noiseAmp / 3f);
                        r += delta;
                        g += delta;
                        b += delta;
                    }

                    buf[i] = ClampByte(b);
                    buf[i + 1] = ClampByte(g);
                    buf[i + 2] = ClampByte(r);
                    buf[i + 3] = 255;
                }
            }
        }

        private static byte ClampByte(float v)
        {
            return v <= 0f ? (byte)0 : (v >= 255f ? (byte)255 : (byte)(v + 0.5f));
        }
    }

    internal static class AppleTheme
    {
        private static string displayFamily;
        private static string textFamily;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SystemParametersInfo(int uiAction, int uiParam, out bool pvParam, int fWinIni);

        private const int SpiGetClientAreaAnimation = 0x1042;
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwaBorderColor = 34;

        internal static bool AnimationsEnabled
        {
            get
            {
                bool enabled;
                try
                {
                    if (SystemParametersInfo(SpiGetClientAreaAnimation, 0, out enabled, 0))
                        return enabled;
                }
                catch { }
                return true;
            }
        }

        internal static BackdropMaterial ParseMaterial(string value)
        {
            string s = QuotaService.NormalizeBackdropStyle(value);
            if (s == "frosted") return BackdropMaterial.Frosted;
            if (s == "opaque") return BackdropMaterial.Opaque;
            return BackdropMaterial.Liquid;
        }

        internal static string MaterialToString(BackdropMaterial material)
        {
            if (material == BackdropMaterial.Frosted) return "frosted";
            if (material == BackdropMaterial.Opaque) return "opaque";
            return "liquid";
        }

        internal static ThemeAppearance ParseTheme(string value)
        {
            return QuotaService.NormalizeThemeMode(value) == "light" ? ThemeAppearance.Light : ThemeAppearance.Dark;
        }

        internal static string ThemeToString(ThemeAppearance theme)
        {
            return theme == ThemeAppearance.Light ? "light" : "dark";
        }

        internal static Font CreateDisplayFont(float sizePt, FontStyle style)
        {
            if (displayFamily == null)
                displayFamily = ResolveFontFamily("Segoe UI Variable Display", "Microsoft YaHei UI", "Segoe UI");
            return new Font(displayFamily, sizePt, style);
        }

        internal static Font CreateTextFont(float sizePt, FontStyle style)
        {
            if (textFamily == null)
                textFamily = ResolveFontFamily("Segoe UI Variable Text", "Microsoft YaHei UI", "Segoe UI");
            return new Font(textFamily, sizePt, style);
        }

        private static string ResolveFontFamily(params string[] candidates)
        {
            try
            {
                using (var installed = new InstalledFontCollection())
                {
                    foreach (string name in candidates)
                    {
                        foreach (FontFamily family in installed.Families)
                        {
                            if (string.Equals(family.Name, name, StringComparison.OrdinalIgnoreCase))
                                return family.Name;
                        }
                    }
                }
            }
            catch { }
            return "Segoe UI";
        }

        internal static void ApplyAppleWindowChrome(IntPtr hwnd, ApplePalette palette)
        {
            if (hwnd == IntPtr.Zero)
                return;
            bool dark = palette == null || palette.IsDark;
            try
            {
                int darkMode = dark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));
            }
            catch { }
            try
            {
                int rounded = 2;
                DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref rounded, sizeof(int));
            }
            catch { }
            try
            {
                Color c = dark ? Color.FromArgb(0x3A, 0x3C, 0x46) : Color.FromArgb(0xC6, 0xC8, 0xD4);
                int borderColorRef = (c.B << 16) | (c.G << 8) | c.R;
                DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref borderColorRef, sizeof(int));
            }
            catch { }
        }

        internal static ApplePalette ResolvePalette(Control control)
        {
            Control cur = control;
            while (cur != null)
            {
                var host = cur as IBackdropHost;
                if (host != null && host.CurrentPalette != null)
                    return host.CurrentPalette;
                cur = cur.Parent;
            }
            return ApplePalette.Create(BackdropMaterial.Opaque, ThemeAppearance.Dark);
        }

        internal static IBackdropHost FindHost(Control control, out int offsetX, out int offsetY)
        {
            offsetX = 0;
            offsetY = 0;
            Control cur = control;
            while (cur != null)
            {
                var host = cur as IBackdropHost;
                if (host != null)
                    return host;
                offsetX += cur.Left;
                offsetY += cur.Top;
                cur = cur.Parent;
            }
            return null;
        }

        internal static void PaintHostBackdrop(Control control, Graphics g)
        {
            int offsetX, offsetY;
            var host = FindHost(control, out offsetX, out offsetY);
            if (host != null && host.CurrentBackdrop != null)
            {
                Bitmap bg = host.CurrentBackdrop;
                var src = new Rectangle(offsetX, offsetY, control.Width, control.Height);
                var dst = new Rectangle(0, 0, control.Width, control.Height);
                g.DrawImage(bg, dst, src, GraphicsUnit.Pixel);
                return;
            }
            var pal = host != null && host.CurrentPalette != null
                ? host.CurrentPalette
                : ApplePalette.Create(BackdropMaterial.Opaque, ThemeAppearance.Dark);
            g.Clear(pal.WindowBg);
        }

        // Renders a real miniature convex Liquid Glass lens slice (subtle optical zoom + shift) inside a rounded capsule!
        internal static void PaintLiquidLensRefraction(Control control, Graphics g, GraphicsPath clipPath, RectangleF localRect, float magnifyFactor)
        {
            int offsetX, offsetY;
            var host = FindHost(control, out offsetX, out offsetY);
            if (host == null || host.CurrentBackdrop == null || host.CurrentPalette == null || host.CurrentPalette.Material != BackdropMaterial.Liquid)
                return;
            Bitmap bg = host.CurrentBackdrop;
            float cx = offsetX + localRect.X + localRect.Width * 0.5f;
            float cy = offsetY + localRect.Y + localRect.Height * 0.5f;
            float sw = localRect.Width / magnifyFactor;
            float sh = localRect.Height / magnifyFactor;
            var src = new RectangleF(cx - sw * 0.5f, cy - sh * 0.5f, sw, sh);
            GraphicsState state = g.Save();
            try
            {
                g.SetClip(clipPath);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(bg, localRect, src, GraphicsUnit.Pixel);
            }
            finally
            {
                g.Restore(state);
            }
        }

        // Draws Apple pointer-tracking caustic light + expanding click ripple wave inside a clipped glass shape
        internal static void DrawInteractiveGlassEffects(Graphics g, GraphicsPath clipPath, RectangleF bounds, ApplePalette pal,
            PointF pointerPt, float pointerAlpha, PointF ripplePt, float rippleProgress, float pressFlash)
        {
            if (pointerAlpha <= 0.01f && rippleProgress <= 0.001f && pressFlash <= 0.01f)
                return;
            GraphicsState state = g.Save();
            try
            {
                g.SetClip(clipPath);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                // 1. Pointer-tracking soft specular light orb (Apple VisionOS / macOS 26 interactive glass lighting)
                if (pointerAlpha > 0.01f)
                {
                    float r = Math.Max(bounds.Width, bounds.Height) * 0.72f;
                    var orbRect = new RectangleF(pointerPt.X - r, pointerPt.Y - r, r * 2f, r * 2f);
                    using (var orbPath = new GraphicsPath())
                    {
                        orbPath.AddEllipse(orbRect);
                        using (var pgb = new PathGradientBrush(orbPath))
                        {
                            int a = (int)Math.Round(pal.PointerGlowColor.A * Math.Min(1f, pointerAlpha));
                            pgb.CenterColor = Color.FromArgb(Math.Max(0, Math.Min(255, a)), pal.PointerGlowColor);
                            pgb.SurroundColors = new[] { Color.FromArgb(0, pal.PointerGlowColor) };
                            g.FillEllipse(pgb, orbRect);
                        }
                    }
                }

                // 2. Instant press caustic bloom at exact press point (feels like compressing a real liquid glass droplet!)
                if (pressFlash > 0.01f)
                {
                    float r = Math.Max(bounds.Width, bounds.Height) * 0.85f;
                    var bloomRect = new RectangleF(ripplePt.X - r, ripplePt.Y - r, r * 2f, r * 2f);
                    using (var bPath = new GraphicsPath())
                    {
                        bPath.AddEllipse(bloomRect);
                        using (var pgb = new PathGradientBrush(bPath))
                        {
                            int a = (int)Math.Round(pal.RippleColor.A * 0.65f * Math.Min(1f, pressFlash));
                            pgb.CenterColor = Color.FromArgb(Math.Max(0, Math.Min(255, a)), pal.RippleColor);
                            pgb.SurroundColors = new[] { Color.FromArgb(0, pal.RippleColor) };
                            g.FillEllipse(pgb, bloomRect);
                        }
                    }
                }

                // 3. Expanding liquid caustic ripple ring on click!
                if (rippleProgress > 0.001f && rippleProgress < 1f)
                {
                    float maxR = (float)Math.Sqrt(bounds.Width * bounds.Width + bounds.Height * bounds.Height) * 0.95f;
                    float eased = 1f - (1f - rippleProgress) * (1f - rippleProgress);
                    float curR = Math.Max(2f, maxR * eased);
                    float fade = (1f - rippleProgress) * (1f - rippleProgress);
                    var ringRect = new RectangleF(ripplePt.X - curR, ripplePt.Y - curR, curR * 2f, curR * 2f);

                    using (var fillPath = new GraphicsPath())
                    {
                        fillPath.AddEllipse(ringRect);
                        using (var pgb = new PathGradientBrush(fillPath))
                        {
                            int fa = (int)Math.Round(pal.RippleColor.A * 0.35f * fade);
                            pgb.CenterColor = Color.FromArgb(0, pal.RippleColor);
                            pgb.SurroundColors = new[] { Color.FromArgb(Math.Max(0, Math.Min(255, fa)), pal.RippleColor) };
                            g.FillEllipse(pgb, ringRect);
                        }
                    }
                    int ra = (int)Math.Round(pal.RippleColor.A * 0.9f * fade);
                    if (ra > 2)
                    {
                        using (var pen = new Pen(Color.FromArgb(Math.Max(0, Math.Min(255, ra)), pal.RippleColor), 1.6f))
                            g.DrawEllipse(pen, ringRect);
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        internal static Color Blend(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        internal static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            float r = Math.Max(0.5f, Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2f));
            float d = r * 2f;
            path.AddArc(bounds.Left, bounds.Top, d, d, 180f, 90f);
            path.AddArc(bounds.Right - d, bounds.Top, d, d, 270f, 90f);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0f, 90f);
            path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        internal static void DrawVectorIcon(Graphics g, AppleIconKind kind, RectangleF rect, Color color, float strokeWidth, float rotationDeg)
        {
            if (kind == AppleIconKind.None)
                return;
            GraphicsState state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float cx = rect.X + rect.Width / 2f;
                float cy = rect.Y + rect.Height / 2f;
                if (Math.Abs(rotationDeg) > 0.01f)
                {
                    g.TranslateTransform(cx, cy);
                    g.RotateTransform(rotationDeg);
                    g.TranslateTransform(-cx, -cy);
                }
                float s = Math.Min(rect.Width, rect.Height);
                using (var pen = new Pen(color, strokeWidth))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;

                    if (kind == AppleIconKind.Plus)
                    {
                        float half = s * 0.34f;
                        g.DrawLine(pen, cx - half, cy, cx + half, cy);
                        g.DrawLine(pen, cx, cy - half, cx, cy + half);
                    }
                    else if (kind == AppleIconKind.Refresh)
                    {
                        float r = s * 0.36f;
                        var arcRect = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);
                        g.DrawArc(pen, arcRect, 22f, 296f);
                        double endRad = -42.0 * Math.PI / 180.0;
                        float ax = cx + (float)(r * Math.Cos(endRad));
                        float ay = cy + (float)(r * Math.Sin(endRad));
                        float tx = (float)(-Math.Sin(endRad));
                        float ty = (float)(Math.Cos(endRad));
                        float rx = (float)Math.Cos(endRad);
                        float ry = (float)Math.Sin(endRad);
                        float wing = s * 0.22f;
                        g.DrawLine(pen, ax, ay, ax - tx * wing * 0.85f + rx * wing * 0.52f, ay - ty * wing * 0.85f + ry * wing * 0.52f);
                        g.DrawLine(pen, ax, ay, ax - tx * wing * 0.55f - rx * wing * 0.82f, ay - ty * wing * 0.55f - ry * wing * 0.82f);
                    }
                    else if (kind == AppleIconKind.Save)
                    {
                        float w = s * 0.66f;
                        float h = s * 0.56f;
                        float left = cx - w / 2f;
                        float right = cx + w / 2f;
                        float bottom = cy + h * 0.52f;
                        float midY = cy + h * 0.05f;
                        g.DrawLines(pen, new[]
                        {
                            new PointF(left, midY),
                            new PointF(left, bottom),
                            new PointF(right, bottom),
                            new PointF(right, midY)
                        });
                        float arrowTop = cy - h * 0.55f;
                        float arrowTip = cy + h * 0.22f;
                        float wing = s * 0.19f;
                        g.DrawLine(pen, cx, arrowTop, cx, arrowTip);
                        g.DrawLine(pen, cx - wing, arrowTip - wing * 0.95f, cx, arrowTip);
                        g.DrawLine(pen, cx + wing, arrowTip - wing * 0.95f, cx, arrowTip);
                    }
                    else if (kind == AppleIconKind.Chart)
                    {
                        float w = s * 0.62f;
                        float bottom = cy + s * 0.30f;
                        float x1 = cx - w * 0.38f;
                        float x2 = cx;
                        float x3 = cx + w * 0.38f;
                        g.DrawLine(pen, x1, bottom, x1, bottom - s * 0.32f);
                        g.DrawLine(pen, x2, bottom, x2, bottom - s * 0.58f);
                        g.DrawLine(pen, x3, bottom, x3, bottom - s * 0.44f);
                    }
                    else if (kind == AppleIconKind.Launch)
                    {
                        float half = s * 0.29f;
                        g.DrawLine(pen, cx - half, cy + half, cx + half, cy - half);
                        g.DrawLine(pen, cx - half * 0.15f, cy - half, cx + half, cy - half);
                        g.DrawLine(pen, cx + half, cy - half, cx + half, cy + half * 0.15f);
                    }
                    else if (kind == AppleIconKind.Power)
                    {
                        float r = s * 0.32f;
                        var arcRect = new RectangleF(cx - r, cy - r + s * 0.04f, r * 2f, r * 2f);
                        g.DrawArc(pen, arcRect, -55f, 290f);
                        g.DrawLine(pen, cx, cy - s * 0.36f, cx, cy - s * 0.02f);
                    }
                    else if (kind == AppleIconKind.Sun)
                    {
                        float r = s * 0.20f;
                        g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                        float r1 = s * 0.31f;
                        float r2 = s * 0.43f;
                        for (int k = 0; k < 8; k++)
                        {
                            double a = k * Math.PI / 4.0;
                            float cos = (float)Math.Cos(a);
                            float sin = (float)Math.Sin(a);
                            g.DrawLine(pen, cx + cos * r1, cy + sin * r1, cx + cos * r2, cy + sin * r2);
                        }
                    }
                    else if (kind == AppleIconKind.Moon)
                    {
                        float r = s * 0.35f;
                        float startAngle = 16f;
                        float sweepAngle = 248f;
                        double a1 = startAngle * Math.PI / 180.0;
                        double a2 = (startAngle + sweepAngle) * Math.PI / 180.0;
                        var p1 = new PointF(cx + (float)(r * Math.Cos(a1)), cy + (float)(r * Math.Sin(a1)));
                        var p2 = new PointF(cx + (float)(r * Math.Cos(a2)), cy + (float)(r * Math.Sin(a2)));
                        using (var moonPath = new GraphicsPath())
                        {
                            moonPath.AddArc(cx - r, cy - r, r * 2f, r * 2f, startAngle, sweepAngle);
                            var c1 = new PointF(cx - r * 0.24f, cy - r * 0.10f);
                            var c2 = new PointF(cx + r * 0.08f, cy + r * 0.30f);
                            moonPath.AddBezier(p2, c1, c2, p1);
                            moonPath.CloseFigure();
                            g.DrawPath(pen, moonPath);
                        }
                    }
                    else if (kind == AppleIconKind.Gear)
                    {
                        float innerR = s * 0.15f;
                        float ringR = s * 0.30f;
                        float toothOut = s * 0.43f;
                        g.DrawEllipse(pen, cx - innerR, cy - innerR, innerR * 2f, innerR * 2f);
                        g.DrawEllipse(pen, cx - ringR, cy - ringR, ringR * 2f, ringR * 2f);
                        for (int k = 0; k < 8; k++)
                        {
                            double a = k * Math.PI / 4.0;
                            float cos = (float)Math.Cos(a);
                            float sin = (float)Math.Sin(a);
                            g.DrawLine(pen, cx + cos * ringR, cy + sin * ringR, cx + cos * toothOut, cy + sin * toothOut);
                        }
                    }
                    else if (kind == AppleIconKind.ChevronLeft)
                    {
                        float dx = s * 0.16f;
                        float dy = s * 0.30f;
                        g.DrawLines(pen, new[]
                        {
                            new PointF(cx + dx, cy - dy),
                            new PointF(cx - dx, cy),
                            new PointF(cx + dx, cy + dy)
                        });
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        internal static void DrawAntigravityEmblem(Graphics g, RectangleF rect, ApplePalette palette)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var bg = new LinearGradientBrush(rect, palette.EmblemBgTop, palette.EmblemBgBottom, 90f))
            using (var rim = new Pen(palette.EmblemRim, 1f))
            {
                g.FillEllipse(bg, rect);
                g.DrawEllipse(rim, rect);
            }
            float x = rect.X;
            float y = rect.Y;
            float s = rect.Width;
            using (var glyph = new Pen(palette.LabelPrimary, Math.Max(1.4f, s * 0.09f)))
            {
                glyph.StartCap = LineCap.Round;
                glyph.EndCap = LineCap.Round;
                g.DrawBezier(glyph,
                    x + s * 0.28f, y + s * 0.72f,
                    x + s * 0.38f, y + s * 0.44f,
                    x + s * 0.44f, y + s * 0.28f,
                    x + s * 0.50f, y + s * 0.28f);
                g.DrawBezier(glyph,
                    x + s * 0.50f, y + s * 0.28f,
                    x + s * 0.56f, y + s * 0.28f,
                    x + s * 0.62f, y + s * 0.44f,
                    x + s * 0.72f, y + s * 0.72f);
                g.DrawLine(glyph, x + s * 0.37f, y + s * 0.58f, x + s * 0.63f, y + s * 0.58f);
            }
        }
    }

    internal sealed class BackdropPanel : Panel
    {
        public BackdropPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            AppleTheme.PaintHostBackdrop(this, e.Graphics);
        }
    }

    internal sealed class BackdropFlowPanel : FlowLayoutPanel
    {
        public BackdropFlowPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            AppleTheme.PaintHostBackdrop(this, e.Graphics);
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate(true);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Invalidate(true);
        }
    }

    // Full Apple WWDC Spring Integrator supporting BOTH critically damped (damping = 1.0)
    // and velocity-preserving elastic under-damped liquid springs (damping < 1.0)!
    internal struct SpringValue
    {
        public float Value;
        public float Velocity;
        public float Target;

        public SpringValue(float initial)
        {
            Value = initial;
            Target = initial;
            Velocity = 0f;
        }

        public bool Step(float dt, float responseSeconds)
        {
            return Step(dt, responseSeconds, 1.0f);
        }

        public bool Step(float dt, float responseSeconds, float dampingRatio)
        {
            if (!AppleTheme.AnimationsEnabled || responseSeconds <= 0.001f)
            {
                bool changed = Math.Abs(Value - Target) > 0.0005f;
                Value = Target;
                Velocity = 0f;
                return changed;
            }
            dt = Math.Min(dt, 0.04f);
            float omega = (float)(2.0 * Math.PI / responseSeconds);
            float x0 = Value - Target;
            float v0 = Velocity;
            float zeta = Math.Max(0.15f, dampingRatio);

            if (Math.Abs(zeta - 1.0f) < 0.005f)
            {
                // Critically damped exact analytical solution
                float exp = (float)Math.Exp(-omega * dt);
                float nextX = (x0 + (v0 + omega * x0) * dt) * exp;
                Velocity = (v0 - (v0 + omega * x0) * omega * dt) * exp;
                Value = Target + nextX;
            }
            else if (zeta < 1.0f)
            {
                // Under-damped exact analytical liquid spring (natural overshoot + velocity continuity!)
                float omegaD = omega * (float)Math.Sqrt(1.0f - zeta * zeta);
                float exp = (float)Math.Exp(-zeta * omega * dt);
                float cos = (float)Math.Cos(omegaD * dt);
                float sin = (float)Math.Sin(omegaD * dt);
                float c1 = x0;
                float c2 = (v0 + zeta * omega * x0) / omegaD;
                float nextX = exp * (c1 * cos + c2 * sin);
                Velocity = exp * ((c2 * omegaD - c1 * zeta * omega) * cos - (c1 * omegaD + c2 * zeta * omega) * sin);
                Value = Target + nextX;
            }
            else
            {
                // Over-damped fallback
                float r = (float)Math.Sqrt(zeta * zeta - 1.0f);
                float r1 = -omega * (zeta - r);
                float r2 = -omega * (zeta + r);
                float c2 = (v0 - r1 * x0) / (r2 - r1);
                float c1 = x0 - c2;
                float e1 = (float)Math.Exp(r1 * dt);
                float e2 = (float)Math.Exp(r2 * dt);
                Value = Target + c1 * e1 + c2 * e2;
                Velocity = c1 * r1 * e1 + c2 * r2 * e2;
            }

            if (Math.Abs(Value - Target) < 0.0012f && Math.Abs(Velocity) < 0.008f)
            {
                Value = Target;
                Velocity = 0f;
                return false;
            }
            return true;
        }
    }

    // Authentic Apple Liquid Glass Segmented Control:
    // under-damped liquid gliding thumb + velocity-driven liquid droplet stretch + convex lens refraction + click caustic!
    internal sealed class AppleSegmentedControl : Control
    {
        private readonly string[] items;
        private int selectedIndex;
        private int hoveredIndex = -1;
        private int pressedIndex = -1;
        private bool hostedOnCard;
        private SpringValue thumbSpring;
        private SpringValue pressScaleSpring;
        private PointF pointerPt;
        private SpringValue pointerAlphaSpring;
        private PointF ripplePt;
        private float rippleProgress = 1f;
        private readonly Timer animTimer = new Timer();
        private long lastTickMs;

        public event EventHandler SelectedIndexChanged;

        public bool HostedOnCard
        {
            get { return hostedOnCard; }
            set { hostedOnCard = value; Invalidate(); }
        }

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                int clamped = Math.Max(0, Math.Min(items.Length - 1, value));
                if (selectedIndex == clamped)
                    return;
                selectedIndex = clamped;
                thumbSpring.Target = selectedIndex;
                StartAnim();
                if (SelectedIndexChanged != null)
                    SelectedIndexChanged(this, EventArgs.Empty);
                Invalidate();
            }
        }

        public AppleSegmentedControl(string[] labels, int initialIndex)
        {
            items = labels;
            selectedIndex = Math.Max(0, Math.Min(labels.Length - 1, initialIndex));
            thumbSpring = new SpringValue(selectedIndex);
            pressScaleSpring = new SpringValue(1f);
            pointerAlphaSpring = new SpringValue(0f);
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            animTimer.Interval = 16;
            animTimer.Tick += OnAnimTick;
        }

        internal void SetIndexImmediate(int index)
        {
            selectedIndex = Math.Max(0, Math.Min(items.Length - 1, index));
            thumbSpring = new SpringValue(selectedIndex);
            Invalidate();
        }

        private int Px(int v)
        {
            return (int)Math.Round(v * DeviceDpi / 96f);
        }

        internal Size MeasureIdealSize(Font font)
        {
            int maxItemW = 0;
            for (int i = 0; i < items.Length; i++)
            {
                Size sz = TextRenderer.MeasureText(items[i], font, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                if (sz.Width > maxItemW)
                    maxItemW = sz.Width;
            }
            int segW = maxItemW + Px(14);
            return new Size(segW * items.Length + Px(6), Px(28));
        }

        private void StartAnim()
        {
            lastTickMs = Environment.TickCount;
            if (!animTimer.Enabled)
                animTimer.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            long now = Environment.TickCount;
            float dt = Math.Max(0.004f, Math.Min(0.04f, (now - lastTickMs) / 1000f));
            lastTickMs = now;
            bool a = thumbSpring.Step(dt, 0.28f, 0.74f); // liquid elastic glide
            bool b = pressScaleSpring.Step(dt, 0.22f, 0.68f);
            bool c = pointerAlphaSpring.Step(dt, 0.16f, 1.0f);
            bool d = false;
            if (rippleProgress < 1f)
            {
                rippleProgress = Math.Min(1f, rippleProgress + dt / 0.36f);
                d = rippleProgress < 1f;
            }
            Invalidate();
            if (!a && !b && !c && !d)
                animTimer.Stop();
        }

        private int HitIndex(Point pt)
        {
            float pad = Px(2);
            float innerW = Math.Max(1f, Width - pad * 2f);
            float segW = innerW / items.Length;
            int idx = (int)Math.Floor((pt.X - pad) / segW);
            return Math.Max(0, Math.Min(items.Length - 1, idx));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            pointerPt = e.Location;
            pointerAlphaSpring.Target = 1f;
            int idx = HitIndex(e.Location);
            if (hoveredIndex != idx)
                hoveredIndex = idx;
            StartAnim();
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoveredIndex = -1;
            pressedIndex = -1;
            pressScaleSpring.Target = 1f;
            pointerAlphaSpring.Target = 0f;
            StartAnim();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                pressedIndex = HitIndex(e.Location);
                ripplePt = e.Location;
                pressScaleSpring.Target = 0.94f;
                StartAnim();
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && pressedIndex >= 0)
            {
                int idx = HitIndex(e.Location);
                pressedIndex = -1;
                pressScaleSpring.Target = 1f;
                pressScaleSpring.Velocity = 1.6f; // subtle spring pop on release
                if (ClientRectangle.Contains(e.Location))
                {
                    ripplePt = e.Location;
                    rippleProgress = 0.01f;
                    SelectedIndex = idx;
                }
                StartAnim();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            AppleTheme.PaintHostBackdrop(this, e.Graphics);
            if (hostedOnCard)
            {
                var pal = AppleTheme.ResolvePalette(this);
                using (var b = new SolidBrush(pal.CardBg))
                    e.Graphics.FillRectangle(b, ClientRectangle);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var pal = AppleTheme.ResolvePalette(this);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var trackRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float trackRadius = trackRect.Height / 2f;
            using (var trackPath = AppleTheme.RoundedRect(trackRect, trackRadius))
            using (var trackFill = new SolidBrush(pal.SegmentedTrackBg))
            using (var trackRim = new Pen(pal.SegmentedTrackBorder, 1f))
            {
                g.FillPath(trackFill, trackPath);
                g.DrawPath(trackRim, trackPath);
                AppleTheme.DrawInteractiveGlassEffects(g, trackPath, trackRect, pal, pointerPt, pointerAlphaSpring.Value * 0.55f, ripplePt, rippleProgress, pressedIndex >= 0 ? 0.5f : 0f);
            }

            float pad = Px(2);
            float innerW = Math.Max(1f, Width - pad * 2f - 1f);
            float segW = innerW / items.Length;
            // Velocity-driven liquid droplet stretch! (Stretches horizontally while sliding between modes)
            float velStretch = Math.Min(segW * 0.22f, Math.Abs(thumbSpring.Velocity) * Px(3));
            float scale = Math.Max(0.90f, Math.Min(1.06f, pressScaleSpring.Value));
            float baseW = segW + velStretch;
            float thumbW = baseW * scale;
            float thumbH = Math.Max(4f, (Height - pad * 2f - 1f) * (pressedIndex >= 0 ? 0.94f : 1f));
            float center = pad + (thumbSpring.Value + 0.5f) * segW;
            float thumbX = Math.Max(pad, Math.Min(Width - pad - thumbW - 1f, center - thumbW * 0.5f));
            float thumbY = (Height - thumbH) * 0.5f - 0.5f;
            var thumbRect = new RectangleF(thumbX, thumbY, thumbW, thumbH);
            float thumbRadius = thumbH / 2f;

            var shadowRect = new RectangleF(thumbX, thumbY + 1.2f, thumbW, thumbH);
            using (var shPath = AppleTheme.RoundedRect(shadowRect, thumbRadius))
            using (var shBrush = new SolidBrush(pal.SegmentedThumbShadow))
                g.FillPath(shBrush, shPath);

            using (var thPath = AppleTheme.RoundedRect(thumbRect, thumbRadius))
            using (var thBrush = new SolidBrush(pal.SegmentedThumbBg))
            {
                // Mini convex lens refraction inside the gliding Liquid Glass thumb!
                AppleTheme.PaintLiquidLensRefraction(this, g, thPath, thumbRect, 1.12f);
                g.FillPath(thBrush, thPath);
                if (pal.Material == BackdropMaterial.Liquid)
                    AppleBackdropRenderer.DrawCornerFresnelRim(g, thumbRect, thumbRadius, pal.SpecularCornerLight, pal.SpecularBounceLight, 1.2f);
                else
                {
                    using (var thRim = new Pen(pal.SegmentedThumbBorder, 1f))
                        g.DrawPath(thRim, thPath);
                }
            }

            for (int i = 0; i < items.Length; i++)
            {
                var cell = new Rectangle((int)Math.Round(pad + i * segW), pressedIndex == i ? 1 : 0, (int)Math.Round(segW), Height);
                bool active = i == selectedIndex;
                Color fg = active ? pal.LabelPrimary : (hoveredIndex == i ? pal.LabelSecondary : pal.LabelTertiary);
                TextRenderer.DrawText(g, items[i], Font, cell, fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                animTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    // Apple iOS 26 / macOS 26 Liquid Glass Toggle Switch:
    // Under-damped liquid spring slide + thumb morphs into magnified translucent glass droplet while pressed!
    internal sealed class AppleToggleSwitch : Control
    {
        private bool isChecked;
        private bool pressed;
        private bool hostedOnCard;
        private SpringValue thumbSpring;
        private SpringValue hoverSpring;
        private SpringValue morphSpring; // 0 = crisp white pill, 1 = magnified Liquid Glass droplet while manipulating!
        private readonly Timer animTimer = new Timer();
        private long lastTickMs;

        public event EventHandler CheckedChanged;

        public bool HostedOnCard
        {
            get { return hostedOnCard; }
            set { hostedOnCard = value; Invalidate(); }
        }

        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value)
                    return;
                isChecked = value;
                thumbSpring.Target = isChecked ? 1f : 0f;
                StartAnim();
                if (CheckedChanged != null)
                    CheckedChanged(this, EventArgs.Empty);
                Invalidate();
            }
        }

        internal void SetCheckedSilent(bool value)
        {
            isChecked = value;
            thumbSpring = new SpringValue(value ? 1f : 0f);
            Invalidate();
        }

        public AppleToggleSwitch(string label, bool initial)
        {
            Text = label;
            AccessibleName = label;
            isChecked = initial;
            thumbSpring = new SpringValue(initial ? 1f : 0f);
            hoverSpring = new SpringValue(0f);
            morphSpring = new SpringValue(0f);
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            animTimer.Interval = 16;
            animTimer.Tick += OnAnimTick;
        }

        private int Px(int v)
        {
            return (int)Math.Round(v * DeviceDpi / 96f);
        }

        internal Size MeasureIdealSize(Font font)
        {
            int trackW = Px(36);
            if (string.IsNullOrEmpty(Text))
                return new Size(trackW + Px(4), Px(24));
            int gap = Px(8);
            Size textSize = TextRenderer.MeasureText(Text, font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            return new Size(trackW + gap + textSize.Width + Px(6), Px(26));
        }

        private void StartAnim()
        {
            lastTickMs = Environment.TickCount;
            if (!animTimer.Enabled)
                animTimer.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            long now = Environment.TickCount;
            float dt = Math.Max(0.004f, Math.Min(0.04f, (now - lastTickMs) / 1000f));
            lastTickMs = now;
            bool a = thumbSpring.Step(dt, 0.28f, 0.72f); // smooth liquid bounce
            bool b = hoverSpring.Step(dt, 0.16f, 1.0f);
            bool c = morphSpring.Step(dt, 0.22f, 0.75f);
            Invalidate();
            if (!a && !b && !c)
                animTimer.Stop();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hoverSpring.Target = 1f;
            StartAnim();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            pressed = false;
            hoverSpring.Target = 0f;
            morphSpring.Target = 0f;
            StartAnim();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                pressed = true;
                morphSpring.Target = 1f;
                StartAnim();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (pressed && e.Button == MouseButtons.Left)
            {
                pressed = false;
                morphSpring.Target = 0f;
                if (ClientRectangle.Contains(e.Location))
                    Checked = !Checked;
                StartAnim();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                Checked = !Checked;
                e.Handled = true;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            AppleTheme.PaintHostBackdrop(this, e.Graphics);
            var pal = AppleTheme.ResolvePalette(this);
            using (var b = new SolidBrush(hostedOnCard ? pal.CardBg : pal.ControlStripBg))
                e.Graphics.FillRectangle(b, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var pal = AppleTheme.ResolvePalette(this);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float trackW = Px(34);
            float trackH = Px(19);
            float trackX = string.IsNullOrEmpty(Text) ? (Width - trackW) * 0.5f : 1.5f;
            float trackY = (Height - trackH) / 2f;
            var trackRect = new RectangleF(trackX, trackY, trackW, trackH);

            float pos = Math.Max(-0.08f, Math.Min(1.08f, thumbSpring.Value));
            float posClamped = Math.Max(0f, Math.Min(1f, pos));
            Color offColor = AppleTheme.Blend(pal.SwitchTrackOff, pal.SwitchTrackOffHover, hoverSpring.Value);
            Color trackColor = AppleTheme.Blend(offColor, pal.SwitchTrackOn, posClamped);
            using (var trackPath = AppleTheme.RoundedRect(trackRect, trackH / 2f))
            using (var brush = new SolidBrush(trackColor))
            {
                g.FillPath(brush, trackPath);
            }

            // Liquid Glass Droplet Morph while manipulating (Apple iOS 26 UISwitch!)
            float m = Math.Max(0f, Math.Min(1.15f, morphSpring.Value));
            float pad = Px(2);
            float baseKnobH = trackH - pad * 2f;
            float knobH = baseKnobH + Px(3) * m;
            float knobW = baseKnobH + Px(6) * m;
            float travel = trackW - pad * 2f - knobW;
            float knobX = trackRect.X + pad + travel * posClamped;
            float knobY = (Height - knobH) * 0.5f;

            var shadowRect = new RectangleF(knobX, knobY + 1.0f, knobW, knobH);
            using (var shadowPath = AppleTheme.RoundedRect(shadowRect, knobH / 2f))
            using (var shadowBrush = new SolidBrush(pal.SwitchThumbShadow))
                g.FillPath(shadowBrush, shadowPath);

            var knobRect = new RectangleF(knobX, knobY, knobW, knobH);
            using (var knobPath = AppleTheme.RoundedRect(knobRect, knobH / 2f))
            {
                int solidAlpha = (int)Math.Round(255 - m * 125f);
                Color thumbFill = Color.FromArgb(Math.Max(110, Math.Min(255, solidAlpha)), pal.SwitchThumb);
                using (var knobBrush = new SolidBrush(thumbFill))
                    g.FillPath(knobBrush, knobPath);
                if (m > 0.08f)
                    AppleBackdropRenderer.DrawCornerFresnelRim(g, knobRect, knobH / 2f, Color.FromArgb(245, 255, 255, 255), Color.FromArgb(160, 200, 235, 255), 1.3f);
            }

            if (!string.IsNullOrEmpty(Text))
            {
                int textX = (int)Math.Ceiling(trackW) + Px(9);
                Color textColor = (hoverSpring.Value > 0.3f || isChecked) ? pal.LabelSecondary : pal.LabelTertiary;
                TextRenderer.DrawText(g, Text, Font, new Rectangle(textX, 0, Math.Max(0, Width - textX), Height),
                    textColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                animTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    // Apple .glassEffect().interactive() Pill Button:
    // - Miniature convex Liquid Glass lens magnification
    // - Pointer-tracking caustic specular light orb
    // - Instant pointer-down physical spring compression + internal caustic bloom
    // - Release elastic spring overshoot bounce + expanding liquid ripple ring!
    internal sealed class ApplePillButton : Control
    {
        private readonly AppleIconKind iconKind;
        private AppleButtonTone tone;
        private bool pressed;
        private SpringValue hoverSpring;
        private SpringValue scaleSpring;
        private SpringValue pressFlashSpring;
        private PointF pointerPt;
        private PointF ripplePt;
        private float rippleProgress = 1f;
        private readonly Timer animTimer = new Timer();
        private long lastTickMs;

        public AppleButtonTone Tone
        {
            get { return tone; }
            set
            {
                if (tone == value)
                    return;
                tone = value;
                Invalidate();
            }
        }

        public ApplePillButton(string text, AppleIconKind icon, AppleButtonTone tone, Action onClick)
        {
            Text = text;
            AccessibleName = text;
            iconKind = icon;
            this.tone = tone;
            hoverSpring = new SpringValue(0f);
            scaleSpring = new SpringValue(1f);
            pressFlashSpring = new SpringValue(0f);
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            animTimer.Interval = 16;
            animTimer.Tick += OnAnimTick;
            if (onClick != null)
                Click += delegate { onClick(); };
        }

        // Allows visual preview capture of an active pressed/clicked liquid glass state!
        internal void SetPreviewInteractiveState(bool isPressed, float ripple)
        {
            pressed = isPressed;
            hoverSpring = new SpringValue(isPressed ? 1f : 0f);
            scaleSpring = new SpringValue(isPressed ? 0.94f : 1f);
            pressFlashSpring = new SpringValue(isPressed ? 1f : 0f);
            pointerPt = new PointF(Width * 0.42f, Height * 0.45f);
            ripplePt = pointerPt;
            rippleProgress = ripple;
            Invalidate();
        }

        private int Px(int v)
        {
            return (int)Math.Round(v * DeviceDpi / 96f);
        }

        internal int MeasureIdealWidth(Font font)
        {
            Size textSize = TextRenderer.MeasureText(Text, font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int iconSpace = iconKind == AppleIconKind.None ? 0 : Px(13) + Px(6);
            return Px(24) + iconSpace + textSize.Width;
        }

        private void StartAnim()
        {
            lastTickMs = Environment.TickCount;
            if (!animTimer.Enabled)
                animTimer.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            long now = Environment.TickCount;
            float dt = Math.Max(0.004f, Math.Min(0.04f, (now - lastTickMs) / 1000f));
            lastTickMs = now;
            bool a = hoverSpring.Step(dt, 0.16f, 1.0f);
            bool b = scaleSpring.Step(dt, 0.26f, 0.64f); // liquid elastic bounce!
            bool c = pressFlashSpring.Step(dt, 0.20f, 1.0f);
            bool d = false;
            if (rippleProgress < 1f)
            {
                rippleProgress = Math.Min(1f, rippleProgress + dt / 0.42f);
                d = rippleProgress < 1f;
            }
            Invalidate();
            if (!a && !b && !c && !d)
                animTimer.Stop();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hoverSpring.Target = 1f;
            StartAnim();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            pointerPt = e.Location;
            if (hoverSpring.Target < 1f)
                hoverSpring.Target = 1f;
            StartAnim();
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            pressed = false;
            hoverSpring.Target = 0f;
            scaleSpring.Target = 1f;
            pressFlashSpring.Target = 0f;
            StartAnim();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled)
            {
                pressed = true;
                pointerPt = e.Location;
                ripplePt = e.Location;
                scaleSpring.Target = 0.925f;
                pressFlashSpring.Target = 1f;
                StartAnim();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (pressed)
            {
                pressed = false;
                scaleSpring.Target = 1f;
                scaleSpring.Velocity = 2.1f; // tactile spring pop on release!
                pressFlashSpring.Target = 0f;
                if (ClientRectangle.Contains(e.Location))
                {
                    ripplePt = e.Location;
                    rippleProgress = 0.01f;
                }
                StartAnim();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && Enabled)
            {
                ripplePt = new PointF(Width * 0.5f, Height * 0.5f);
                rippleProgress = 0.01f;
                scaleSpring.Value = 0.93f;
                scaleSpring.Target = 1f;
                scaleSpring.Velocity = 1.8f;
                StartAnim();
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            AppleTheme.PaintHostBackdrop(this, e.Graphics);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var pal = AppleTheme.ResolvePalette(this);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float scale = Math.Max(0.88f, Math.Min(1.06f, scaleSpring.Value));
            float insetX = Math.Max(0.5f, (Width * (1f - scale)) * 0.5f + 0.5f);
            float insetY = Math.Max(0.5f, (Height * (1f - scale)) * 0.5f + 0.5f);
            var rect = new RectangleF(insetX, insetY, Math.Max(4f, Width - insetX * 2f - 1f), Math.Max(4f, Height - insetY * 2f - 1f));
            float radius = pal.Material == BackdropMaterial.Liquid ? Math.Min(rect.Height * 0.48f, Px(12)) : Px(9);

            Color bg;
            Color border;
            Color borderTop;
            Color fg;
            float h = hoverSpring.Value;
            float pFlash = pressFlashSpring.Value;

            if (tone == AppleButtonTone.Accent)
            {
                bg = AppleTheme.Blend(AppleTheme.Blend(pal.AccentPillBg, pal.AccentPillBgHover, h), pal.AccentPillBgPressed, pFlash);
                border = AppleTheme.Blend(pal.AccentPillBorder, pal.SystemBlueLight, Math.Max(h, pFlash) * 0.5f);
                borderTop = AppleTheme.Blend(pal.AccentPillBorderTop, pal.SystemBlueLight, h * 0.35f);
                fg = pal.AccentPillText;
            }
            else if (tone == AppleButtonTone.GhostDanger)
            {
                bg = AppleTheme.Blend(AppleTheme.Blend(pal.DangerBg, pal.DangerBgHover, h), pal.DangerBgPressed, pFlash);
                border = AppleTheme.Blend(pal.DangerBorder, pal.DangerBorderHover, Math.Max(h, pFlash));
                borderTop = AppleTheme.Blend(pal.PillBorderTop, pal.DangerBorderHover, Math.Max(h, pFlash));
                fg = AppleTheme.Blend(pal.DangerText, pal.DangerTextHover, Math.Max(h, pFlash));
            }
            else
            {
                bg = AppleTheme.Blend(AppleTheme.Blend(pal.PillBg, pal.PillBgHover, h), pal.PillBgPressed, pFlash);
                border = AppleTheme.Blend(pal.PillBorder, pal.PillBorderHover, Math.Max(h, pFlash));
                borderTop = AppleTheme.Blend(pal.PillBorderTop, pal.PillBorderHover, Math.Max(h, pFlash));
                fg = AppleTheme.Blend(pal.LabelSecondary, pal.LabelPrimary, Math.Max(h, pFlash));
            }

            if (!Enabled)
                fg = pal.LabelQuaternary;

            using (var path = AppleTheme.RoundedRect(rect, radius))
            using (var fill = new SolidBrush(bg))
            {
                // Mini convex lens magnification in Liquid Glass mode (magnifies slightly MORE while pressed!)
                float mag = 1.07f + pFlash * 0.08f + h * 0.02f;
                AppleTheme.PaintLiquidLensRefraction(this, g, path, rect, mag);

                g.FillPath(fill, path);

                // Top specular glass highlight inside pill in Liquid mode
                if (pal.Material == BackdropMaterial.Liquid)
                {
                    GraphicsState clip = g.Save();
                    try
                    {
                        g.SetClip(path);
                        var topSheen = new RectangleF(rect.X, rect.Y, rect.Width, rect.Height * 0.48f);
                        Color sheenTop = pal.IsDark ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(145, 255, 255, 255);
                        using (var sb = new LinearGradientBrush(topSheen, sheenTop, Color.FromArgb(0, sheenTop), 90f))
                            g.FillRectangle(sb, topSheen);
                    }
                    finally { g.Restore(clip); }
                }

                // Pointer-tracking caustic orb + press bloom + expanding click ripple wave!
                AppleTheme.DrawInteractiveGlassEffects(g, path, rect, pal, pointerPt, h, ripplePt, rippleProgress, pFlash);

                if (pal.Material == BackdropMaterial.Liquid)
                {
                    Color rimA = AppleTheme.Blend(pal.SpecularCornerLight, Color.White, pFlash * 0.5f);
                    Color rimB = tone == AppleButtonTone.Accent ? pal.AccentPillBorder : pal.SpecularBounceLight;
                    AppleBackdropRenderer.DrawCornerFresnelRim(g, rect, radius, rimA, rimB, 1.25f);
                }
                else
                {
                    using (var rimBrush = new LinearGradientBrush(rect, borderTop, border, 90f))
                    using (var rim = new Pen(rimBrush, 1f))
                        g.DrawPath(rim, path);
                }
            }

            Size textSize = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int iconPx = iconKind == AppleIconKind.None ? 0 : Px(13);
            int iconGap = iconKind == AppleIconKind.None ? 0 : Px(6);
            int contentW = iconPx + iconGap + textSize.Width;
            int startX = Math.Max(Px(6), (Width - contentW) / 2);
            int yOffset = pFlash > 0.45f ? 1 : 0;

            if (iconKind != AppleIconKind.None)
            {
                var iconRect = new RectangleF(startX, (Height - iconPx) / 2f + yOffset, iconPx, iconPx);
                AppleTheme.DrawVectorIcon(g, iconKind, iconRect, fg, Math.Max(1.45f, DeviceDpi / 96f * 1.6f), 0f);
            }

            int textX = startX + iconPx + iconGap;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(textX, yOffset, Math.Max(0, Width - textX - Px(4)), Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                animTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    // Circular Apple Liquid Glass Icon Button:
    // Elastic press bounce, caustic click ripple, convex glass lens, smooth spin for Refresh, and spring rotation for Sun/Moon!
    internal sealed class AppleIconButton : Control
    {
        private AppleIconKind iconKind;
        private bool pressed;
        private bool spinning;
        private float spinAngle;
        private float spinSpeed;
        private SpringValue iconRotateSpring;
        private SpringValue hoverSpring;
        private SpringValue scaleSpring;
        private SpringValue pressFlashSpring;
        private PointF pointerPt;
        private PointF ripplePt;
        private float rippleProgress = 1f;
        private readonly Timer animTimer = new Timer();
        private long lastTickMs;

        public AppleIconKind IconKind
        {
            get { return iconKind; }
            set
            {
                if (iconKind == value)
                    return;
                iconKind = value;
                Invalidate();
            }
        }

        public AppleIconButton(AppleIconKind icon, string accessibleName, Action onClick)
        {
            iconKind = icon;
            AccessibleName = accessibleName;
            hoverSpring = new SpringValue(0f);
            scaleSpring = new SpringValue(1f);
            pressFlashSpring = new SpringValue(0f);
            iconRotateSpring = new SpringValue(0f);
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            animTimer.Interval = 16;
            animTimer.Tick += OnAnimTick;
            if (onClick != null)
                Click += delegate { onClick(); };
        }

        internal void TriggerFlipSpin()
        {
            iconRotateSpring.Value = -140f;
            iconRotateSpring.Target = 0f;
            iconRotateSpring.Velocity = 240f;
            StartAnim();
        }

        public void SetSpinning(bool busy)
        {
            if (spinning == busy)
                return;
            spinning = busy;
            Enabled = !busy;
            if (!busy && spinAngle > 0.1f)
            {
                // Smoothly finish the current revolution instead of snapping abruptly to 0!
                iconRotateSpring.Value = spinAngle;
                iconRotateSpring.Target = 360f;
                iconRotateSpring.Velocity = spinSpeed;
                spinAngle = 0f;
                spinSpeed = 0f;
            }
            StartAnim();
            Invalidate();
        }

        private void StartAnim()
        {
            lastTickMs = Environment.TickCount;
            if (!animTimer.Enabled)
                animTimer.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            long now = Environment.TickCount;
            float dt = Math.Max(0.004f, Math.Min(0.04f, (now - lastTickMs) / 1000f));
            lastTickMs = now;
            bool a = hoverSpring.Step(dt, 0.16f, 1.0f);
            bool b = scaleSpring.Step(dt, 0.26f, 0.62f);
            bool c = pressFlashSpring.Step(dt, 0.20f, 1.0f);
            bool d = iconRotateSpring.Step(dt, 0.36f, 0.78f);
            if (!d && Math.Abs(iconRotateSpring.Target - 360f) < 0.1f)
                iconRotateSpring = new SpringValue(0f);
            bool r = false;
            if (rippleProgress < 1f)
            {
                rippleProgress = Math.Min(1f, rippleProgress + dt / 0.38f);
                r = rippleProgress < 1f;
            }
            if (spinning && AppleTheme.AnimationsEnabled)
            {
                // Smooth ease-in to 340 deg/s rotation
                spinSpeed += (340f - spinSpeed) * Math.Min(1f, dt * 8f);
                spinAngle = (spinAngle + dt * spinSpeed) % 360f;
            }
            Invalidate();
            if (!a && !b && !c && !d && !r && !spinning)
                animTimer.Stop();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hoverSpring.Target = 1f;
            StartAnim();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            pointerPt = e.Location;
            StartAnim();
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            pressed = false;
            hoverSpring.Target = 0f;
            scaleSpring.Target = 1f;
            pressFlashSpring.Target = 0f;
            StartAnim();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled)
            {
                pressed = true;
                pointerPt = e.Location;
                ripplePt = e.Location;
                scaleSpring.Target = 0.88f;
                pressFlashSpring.Target = 1f;
                StartAnim();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (pressed)
            {
                pressed = false;
                scaleSpring.Target = 1f;
                scaleSpring.Velocity = 2.4f;
                pressFlashSpring.Target = 0f;
                if (ClientRectangle.Contains(e.Location))
                {
                    ripplePt = e.Location;
                    rippleProgress = 0.01f;
                }
                StartAnim();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            AppleTheme.PaintHostBackdrop(this, e.Graphics);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var pal = AppleTheme.ResolvePalette(this);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float scale = Math.Max(0.84f, Math.Min(1.08f, scaleSpring.Value));
            float inset = Math.Max(0.5f, (Math.Min(Width, Height) * (1f - scale)) * 0.5f + 0.5f);
            var circle = new RectangleF(inset, inset, Math.Max(4f, Width - inset * 2f - 1f), Math.Max(4f, Height - inset * 2f - 1f));
            float h = hoverSpring.Value;
            float pFlash = pressFlashSpring.Value;
            Color bg = AppleTheme.Blend(AppleTheme.Blend(pal.PillBg, pal.PillBgHover, h), pal.PillBgPressed, pFlash);
            Color borderTop = AppleTheme.Blend(pal.PillBorderTop, pal.PillBorderHover, Math.Max(h, pFlash));
            Color borderBot = AppleTheme.Blend(pal.PillBorder, pal.PillBorderHover, Math.Max(h, pFlash));
            Color fg = spinning ? pal.SystemBlueLight : AppleTheme.Blend(pal.LabelSecondary, pal.LabelPrimary, Math.Max(h, pFlash));

            using (var cPath = new GraphicsPath())
            {
                cPath.AddEllipse(circle);
                AppleTheme.PaintLiquidLensRefraction(this, g, cPath, circle, 1.12f + pFlash * 0.08f);
                using (var fill = new SolidBrush(bg))
                    g.FillPath(fill, cPath);
                AppleTheme.DrawInteractiveGlassEffects(g, cPath, circle, pal, pointerPt, h, ripplePt, rippleProgress, pFlash);
                if (pal.Material == BackdropMaterial.Liquid)
                    AppleBackdropRenderer.DrawCornerFresnelRim(g, circle, circle.Width / 2f, pal.SpecularCornerLight, pal.SpecularBounceLight, 1.25f);
                else
                {
                    using (var rimBrush = new LinearGradientBrush(circle, borderTop, borderBot, 90f))
                    using (var rim = new Pen(rimBrush, 1f))
                        g.DrawEllipse(rim, circle);
                }
            }

            float iconSize = Math.Min(circle.Width, circle.Height) * 0.54f;
            var iconRect = new RectangleF((Width - iconSize) / 2f, (Height - iconSize) / 2f, iconSize, iconSize);
            float totalAngle = spinning ? spinAngle : iconRotateSpring.Value;
            AppleTheme.DrawVectorIcon(g, iconKind, iconRect, fg, Math.Max(1.4f, DeviceDpi / 96f * 1.5f), totalAngle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                animTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
