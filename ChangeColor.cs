using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Colors;

// 注册命令类（只需1次）
[assembly: CommandClass(typeof(AutoCAD_CSharp_plug_in.ChangeColor))]

namespace AutoCAD_CSharp_plug_in
{
    public class ChangeColor
    {
        // ==========================================
        // 通用改色方法（所有命令共用，只写1次）
        // ==========================================
        private void SetEntityColor(int colorIndex)
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;

            // 选择对象
            PromptSelectionResult selRes = ed.GetSelection();
            if (selRes.Status != PromptStatus.OK) return;

            // 事务修改（AutoCAD 标准安全写法）
            using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                foreach (SelectedObject so in selRes.Value)
                {
                    Entity ent = tr.GetObject(so.ObjectId, OpenMode.ForWrite) as Entity;
                    if (ent != null)
                    {
                        ent.ColorIndex = colorIndex;
                    }
                }
                tr.Commit(); // 提交修改
            }

            ed.WriteMessage($"对象已改为颜色 {colorIndex}");
        }

        // ==========================================
        // 以下自动生成 1 ~ 255 命令
        // ==========================================

        [CommandMethod("1")] public void SetColor1() { SetEntityColor(1); }
        [CommandMethod("2")] public void SetColor2() { SetEntityColor(2); }
        [CommandMethod("3")] public void SetColor3() { SetEntityColor(3); }
        [CommandMethod("4")] public void SetColor4() { SetEntityColor(4); }
        [CommandMethod("5")] public void SetColor5() { SetEntityColor(5); }
        [CommandMethod("6")] public void SetColor6() { SetEntityColor(6); }
        [CommandMethod("7")] public void SetColor7() { SetEntityColor(7); }
        [CommandMethod("8")] public void SetColor8() { SetEntityColor(8); }
        [CommandMethod("9")] public void SetColor9() { SetEntityColor(9); }
        [CommandMethod("10")] public void SetColor10() { SetEntityColor(10); }
        [CommandMethod("11")] public void SetColor11() { SetEntityColor(11); }
        [CommandMethod("12")] public void SetColor12() { SetEntityColor(12); }
        [CommandMethod("13")] public void SetColor13() { SetEntityColor(13); }
        [CommandMethod("14")] public void SetColor14() { SetEntityColor(14); }
        [CommandMethod("15")] public void SetColor15() { SetEntityColor(15); }
        [CommandMethod("16")] public void SetColor16() { SetEntityColor(16); }
        [CommandMethod("17")] public void SetColor17() { SetEntityColor(17); }
        [CommandMethod("18")] public void SetColor18() { SetEntityColor(18); }
        [CommandMethod("19")] public void SetColor19() { SetEntityColor(19); }
        [CommandMethod("20")] public void SetColor20() { SetEntityColor(20); }
        [CommandMethod("21")] public void SetColor21() { SetEntityColor(21); }
        [CommandMethod("22")] public void SetColor22() { SetEntityColor(22); }
        [CommandMethod("23")] public void SetColor23() { SetEntityColor(23); }
        [CommandMethod("24")] public void SetColor24() { SetEntityColor(24); }
        [CommandMethod("25")] public void SetColor25() { SetEntityColor(25); }
        [CommandMethod("26")] public void SetColor26() { SetEntityColor(26); }
        [CommandMethod("27")] public void SetColor27() { SetEntityColor(27); }
        [CommandMethod("28")] public void SetColor28() { SetEntityColor(28); }
        [CommandMethod("29")] public void SetColor29() { SetEntityColor(29); }
        [CommandMethod("30")] public void SetColor30() { SetEntityColor(30); }
        [CommandMethod("31")] public void SetColor31() { SetEntityColor(31); }
        [CommandMethod("32")] public void SetColor32() { SetEntityColor(32); }
        [CommandMethod("33")] public void SetColor33() { SetEntityColor(33); }
        [CommandMethod("34")] public void SetColor34() { SetEntityColor(34); }
        [CommandMethod("35")] public void SetColor35() { SetEntityColor(35); }
        [CommandMethod("36")] public void SetColor36() { SetEntityColor(36); }
        [CommandMethod("37")] public void SetColor37() { SetEntityColor(37); }
        [CommandMethod("38")] public void SetColor38() { SetEntityColor(38); }
        [CommandMethod("39")] public void SetColor39() { SetEntityColor(39); }
        [CommandMethod("40")] public void SetColor40() { SetEntityColor(40); }
        [CommandMethod("41")] public void SetColor41() { SetEntityColor(41); }
        [CommandMethod("42")] public void SetColor42() { SetEntityColor(42); }
        [CommandMethod("43")] public void SetColor43() { SetEntityColor(43); }
        [CommandMethod("44")] public void SetColor44() { SetEntityColor(44); }
        [CommandMethod("45")] public void SetColor45() { SetEntityColor(45); }
        [CommandMethod("46")] public void SetColor46() { SetEntityColor(46); }
        [CommandMethod("47")] public void SetColor47() { SetEntityColor(47); }
        [CommandMethod("48")] public void SetColor48() { SetEntityColor(48); }
        [CommandMethod("49")] public void SetColor49() { SetEntityColor(49); }
        [CommandMethod("50")] public void SetColor50() { SetEntityColor(50); }
        [CommandMethod("51")] public void SetColor51() { SetEntityColor(51); }
        [CommandMethod("52")] public void SetColor52() { SetEntityColor(52); }
        [CommandMethod("53")] public void SetColor53() { SetEntityColor(53); }
        [CommandMethod("54")] public void SetColor54() { SetEntityColor(54); }
        [CommandMethod("55")] public void SetColor55() { SetEntityColor(55); }
        [CommandMethod("56")] public void SetColor56() { SetEntityColor(56); }
        [CommandMethod("57")] public void SetColor57() { SetEntityColor(57); }
        [CommandMethod("58")] public void SetColor58() { SetEntityColor(58); }
        [CommandMethod("59")] public void SetColor59() { SetEntityColor(59); }
        [CommandMethod("60")] public void SetColor60() { SetEntityColor(60); }
        [CommandMethod("61")] public void SetColor61() { SetEntityColor(61); }
        [CommandMethod("62")] public void SetColor62() { SetEntityColor(62); }
        [CommandMethod("63")] public void SetColor63() { SetEntityColor(63); }
        [CommandMethod("64")] public void SetColor64() { SetEntityColor(64); }
        [CommandMethod("65")] public void SetColor65() { SetEntityColor(65); }
        [CommandMethod("66")] public void SetColor66() { SetEntityColor(66); }
        [CommandMethod("67")] public void SetColor67() { SetEntityColor(67); }
        [CommandMethod("68")] public void SetColor68() { SetEntityColor(68); }
        [CommandMethod("69")] public void SetColor69() { SetEntityColor(69); }
        [CommandMethod("70")] public void SetColor70() { SetEntityColor(70); }
        [CommandMethod("71")] public void SetColor71() { SetEntityColor(71); }
        [CommandMethod("72")] public void SetColor72() { SetEntityColor(72); }
        [CommandMethod("73")] public void SetColor73() { SetEntityColor(73); }
        [CommandMethod("74")] public void SetColor74() { SetEntityColor(74); }
        [CommandMethod("75")] public void SetColor75() { SetEntityColor(75); }
        [CommandMethod("76")] public void SetColor76() { SetEntityColor(76); }
        [CommandMethod("77")] public void SetColor77() { SetEntityColor(77); }
        [CommandMethod("78")] public void SetColor78() { SetEntityColor(78); }
        [CommandMethod("79")] public void SetColor79() { SetEntityColor(79); }
        [CommandMethod("80")] public void SetColor80() { SetEntityColor(80); }
        [CommandMethod("81")] public void SetColor81() { SetEntityColor(81); }
        [CommandMethod("82")] public void SetColor82() { SetEntityColor(82); }
        [CommandMethod("83")] public void SetColor83() { SetEntityColor(83); }
        [CommandMethod("84")] public void SetColor84() { SetEntityColor(84); }
        [CommandMethod("85")] public void SetColor85() { SetEntityColor(85); }
        [CommandMethod("86")] public void SetColor86() { SetEntityColor(86); }
        [CommandMethod("87")] public void SetColor87() { SetEntityColor(87); }
        [CommandMethod("88")] public void SetColor88() { SetEntityColor(88); }
        [CommandMethod("89")] public void SetColor89() { SetEntityColor(89); }
        [CommandMethod("90")] public void SetColor90() { SetEntityColor(90); }
        [CommandMethod("91")] public void SetColor91() { SetEntityColor(91); }
        [CommandMethod("92")] public void SetColor92() { SetEntityColor(92); }
        [CommandMethod("93")] public void SetColor93() { SetEntityColor(93); }
        [CommandMethod("94")] public void SetColor94() { SetEntityColor(94); }
        [CommandMethod("95")] public void SetColor95() { SetEntityColor(95); }
        [CommandMethod("96")] public void SetColor96() { SetEntityColor(96); }
        [CommandMethod("97")] public void SetColor97() { SetEntityColor(97); }
        [CommandMethod("98")] public void SetColor98() { SetEntityColor(98); }
        [CommandMethod("99")] public void SetColor99() { SetEntityColor(99); }
        [CommandMethod("100")] public void SetColor100() { SetEntityColor(100); }
        [CommandMethod("101")] public void SetColor101() { SetEntityColor(101); }
        [CommandMethod("102")] public void SetColor102() { SetEntityColor(102); }
        [CommandMethod("103")] public void SetColor103() { SetEntityColor(103); }
        [CommandMethod("104")] public void SetColor104() { SetEntityColor(104); }
        [CommandMethod("105")] public void SetColor105() { SetEntityColor(105); }
        [CommandMethod("106")] public void SetColor106() { SetEntityColor(106); }
        [CommandMethod("107")] public void SetColor107() { SetEntityColor(107); }
        [CommandMethod("108")] public void SetColor108() { SetEntityColor(108); }
        [CommandMethod("109")] public void SetColor109() { SetEntityColor(109); }
        [CommandMethod("110")] public void SetColor110() { SetEntityColor(110); }
        [CommandMethod("111")] public void SetColor111() { SetEntityColor(111); }
        [CommandMethod("112")] public void SetColor112() { SetEntityColor(112); }
        [CommandMethod("113")] public void SetColor113() { SetEntityColor(113); }
        [CommandMethod("114")] public void SetColor114() { SetEntityColor(114); }
        [CommandMethod("115")] public void SetColor115() { SetEntityColor(115); }
        [CommandMethod("116")] public void SetColor116() { SetEntityColor(116); }
        [CommandMethod("117")] public void SetColor117() { SetEntityColor(117); }
        [CommandMethod("118")] public void SetColor118() { SetEntityColor(118); }
        [CommandMethod("119")] public void SetColor119() { SetEntityColor(119); }
        [CommandMethod("120")] public void SetColor120() { SetEntityColor(120); }
        [CommandMethod("121")] public void SetColor121() { SetEntityColor(121); }
        [CommandMethod("122")] public void SetColor122() { SetEntityColor(122); }
        [CommandMethod("123")] public void SetColor123() { SetEntityColor(123); }
        [CommandMethod("124")] public void SetColor124() { SetEntityColor(124); }
        [CommandMethod("125")] public void SetColor125() { SetEntityColor(125); }
        [CommandMethod("126")] public void SetColor126() { SetEntityColor(126); }
        [CommandMethod("127")] public void SetColor127() { SetEntityColor(127); }
        [CommandMethod("128")] public void SetColor128() { SetEntityColor(128); }
        [CommandMethod("129")] public void SetColor129() { SetEntityColor(129); }
        [CommandMethod("130")] public void SetColor130() { SetEntityColor(130); }
        [CommandMethod("131")] public void SetColor131() { SetEntityColor(131); }
        [CommandMethod("132")] public void SetColor132() { SetEntityColor(132); }
        [CommandMethod("133")] public void SetColor133() { SetEntityColor(133); }
        [CommandMethod("134")] public void SetColor134() { SetEntityColor(134); }
        [CommandMethod("135")] public void SetColor135() { SetEntityColor(135); }
        [CommandMethod("136")] public void SetColor136() { SetEntityColor(136); }
        [CommandMethod("137")] public void SetColor137() { SetEntityColor(137); }
        [CommandMethod("138")] public void SetColor138() { SetEntityColor(138); }
        [CommandMethod("139")] public void SetColor139() { SetEntityColor(139); }
        [CommandMethod("140")] public void SetColor140() { SetEntityColor(140); }
        [CommandMethod("141")] public void SetColor141() { SetEntityColor(141); }
        [CommandMethod("142")] public void SetColor142() { SetEntityColor(142); }
        [CommandMethod("143")] public void SetColor143() { SetEntityColor(143); }
        [CommandMethod("144")] public void SetColor144() { SetEntityColor(144); }
        [CommandMethod("145")] public void SetColor145() { SetEntityColor(145); }
        [CommandMethod("146")] public void SetColor146() { SetEntityColor(146); }
        [CommandMethod("147")] public void SetColor147() { SetEntityColor(147); }
        [CommandMethod("148")] public void SetColor148() { SetEntityColor(148); }
        [CommandMethod("149")] public void SetColor149() { SetEntityColor(149); }
        [CommandMethod("150")] public void SetColor150() { SetEntityColor(150); }
        [CommandMethod("151")] public void SetColor151() { SetEntityColor(151); }
        [CommandMethod("152")] public void SetColor152() { SetEntityColor(152); }
        [CommandMethod("153")] public void SetColor153() { SetEntityColor(153); }
        [CommandMethod("154")] public void SetColor154() { SetEntityColor(154); }
        [CommandMethod("155")] public void SetColor155() { SetEntityColor(155); }
        [CommandMethod("156")] public void SetColor156() { SetEntityColor(156); }
        [CommandMethod("157")] public void SetColor157() { SetEntityColor(157); }
        [CommandMethod("158")] public void SetColor158() { SetEntityColor(158); }
        [CommandMethod("159")] public void SetColor159() { SetEntityColor(159); }
        [CommandMethod("160")] public void SetColor160() { SetEntityColor(160); }
        [CommandMethod("161")] public void SetColor161() { SetEntityColor(161); }
        [CommandMethod("162")] public void SetColor162() { SetEntityColor(162); }
        [CommandMethod("163")] public void SetColor163() { SetEntityColor(163); }
        [CommandMethod("164")] public void SetColor164() { SetEntityColor(164); }
        [CommandMethod("165")] public void SetColor165() { SetEntityColor(165); }
        [CommandMethod("166")] public void SetColor166() { SetEntityColor(166); }
        [CommandMethod("167")] public void SetColor167() { SetEntityColor(167); }
        [CommandMethod("168")] public void SetColor168() { SetEntityColor(168); }
        [CommandMethod("169")] public void SetColor169() { SetEntityColor(169); }
        [CommandMethod("170")] public void SetColor170() { SetEntityColor(170); }
        [CommandMethod("171")] public void SetColor171() { SetEntityColor(171); }
        [CommandMethod("172")] public void SetColor172() { SetEntityColor(172); }
        [CommandMethod("173")] public void SetColor173() { SetEntityColor(173); }
        [CommandMethod("174")] public void SetColor174() { SetEntityColor(174); }
        [CommandMethod("175")] public void SetColor175() { SetEntityColor(175); }
        [CommandMethod("176")] public void SetColor176() { SetEntityColor(176); }
        [CommandMethod("177")] public void SetColor177() { SetEntityColor(177); }
        [CommandMethod("178")] public void SetColor178() { SetEntityColor(178); }
        [CommandMethod("179")] public void SetColor179() { SetEntityColor(179); }
        [CommandMethod("180")] public void SetColor180() { SetEntityColor(180); }
        [CommandMethod("181")] public void SetColor181() { SetEntityColor(181); }
        [CommandMethod("182")] public void SetColor182() { SetEntityColor(182); }
        [CommandMethod("183")] public void SetColor183() { SetEntityColor(183); }
        [CommandMethod("184")] public void SetColor184() { SetEntityColor(184); }
        [CommandMethod("185")] public void SetColor185() { SetEntityColor(185); }
        [CommandMethod("186")] public void SetColor186() { SetEntityColor(186); }
        [CommandMethod("187")] public void SetColor187() { SetEntityColor(187); }
        [CommandMethod("188")] public void SetColor188() { SetEntityColor(188); }
        [CommandMethod("189")] public void SetColor189() { SetEntityColor(189); }
        [CommandMethod("190")] public void SetColor190() { SetEntityColor(190); }
        [CommandMethod("191")] public void SetColor191() { SetEntityColor(191); }
        [CommandMethod("192")] public void SetColor192() { SetEntityColor(192); }
        [CommandMethod("193")] public void SetColor193() { SetEntityColor(193); }
        [CommandMethod("194")] public void SetColor194() { SetEntityColor(194); }
        [CommandMethod("195")] public void SetColor195() { SetEntityColor(195); }
        [CommandMethod("196")] public void SetColor196() { SetEntityColor(196); }
        [CommandMethod("197")] public void SetColor197() { SetEntityColor(197); }
        [CommandMethod("198")] public void SetColor198() { SetEntityColor(198); }
        [CommandMethod("199")] public void SetColor199() { SetEntityColor(199); }
        [CommandMethod("200")] public void SetColor200() { SetEntityColor(200); }
        [CommandMethod("201")] public void SetColor201() { SetEntityColor(201); }
        [CommandMethod("202")] public void SetColor202() { SetEntityColor(202); }
        [CommandMethod("203")] public void SetColor203() { SetEntityColor(203); }
        [CommandMethod("204")] public void SetColor204() { SetEntityColor(204); }
        [CommandMethod("205")] public void SetColor205() { SetEntityColor(205); }
        [CommandMethod("206")] public void SetColor206() { SetEntityColor(206); }
        [CommandMethod("207")] public void SetColor207() { SetEntityColor(207); }
        [CommandMethod("208")] public void SetColor208() { SetEntityColor(208); }
        [CommandMethod("209")] public void SetColor209() { SetEntityColor(209); }
        [CommandMethod("210")] public void SetColor210() { SetEntityColor(210); }
        [CommandMethod("211")] public void SetColor211() { SetEntityColor(211); }
        [CommandMethod("212")] public void SetColor212() { SetEntityColor(212); }
        [CommandMethod("213")] public void SetColor213() { SetEntityColor(213); }
        [CommandMethod("214")] public void SetColor214() { SetEntityColor(214); }
        [CommandMethod("215")] public void SetColor215() { SetEntityColor(215); }
        [CommandMethod("216")] public void SetColor216() { SetEntityColor(216); }
        [CommandMethod("217")] public void SetColor217() { SetEntityColor(217); }
        [CommandMethod("218")] public void SetColor218() { SetEntityColor(218); }
        [CommandMethod("219")] public void SetColor219() { SetEntityColor(219); }
        [CommandMethod("220")] public void SetColor220() { SetEntityColor(220); }
        [CommandMethod("221")] public void SetColor221() { SetEntityColor(221); }
        [CommandMethod("222")] public void SetColor222() { SetEntityColor(222); }
        [CommandMethod("223")] public void SetColor223() { SetEntityColor(223); }
        [CommandMethod("224")] public void SetColor224() { SetEntityColor(224); }
        [CommandMethod("225")] public void SetColor225() { SetEntityColor(225); }
        [CommandMethod("226")] public void SetColor226() { SetEntityColor(226); }
        [CommandMethod("227")] public void SetColor227() { SetEntityColor(227); }
        [CommandMethod("228")] public void SetColor228() { SetEntityColor(228); }
        [CommandMethod("229")] public void SetColor229() { SetEntityColor(229); }
        [CommandMethod("230")] public void SetColor230() { SetEntityColor(230); }
        [CommandMethod("231")] public void SetColor231() { SetEntityColor(231); }
        [CommandMethod("232")] public void SetColor232() { SetEntityColor(232); }
        [CommandMethod("233")] public void SetColor233() { SetEntityColor(233); }
        [CommandMethod("234")] public void SetColor234() { SetEntityColor(234); }
        [CommandMethod("235")] public void SetColor235() { SetEntityColor(235); }
        [CommandMethod("236")] public void SetColor236() { SetEntityColor(236); }
        [CommandMethod("237")] public void SetColor237() { SetEntityColor(237); }
        [CommandMethod("238")] public void SetColor238() { SetEntityColor(238); }
        [CommandMethod("239")] public void SetColor239() { SetEntityColor(239); }
        [CommandMethod("240")] public void SetColor240() { SetEntityColor(240); }
        [CommandMethod("241")] public void SetColor241() { SetEntityColor(241); }
        [CommandMethod("242")] public void SetColor242() { SetEntityColor(242); }
        [CommandMethod("243")] public void SetColor243() { SetEntityColor(243); }
        [CommandMethod("244")] public void SetColor244() { SetEntityColor(244); }
        [CommandMethod("245")] public void SetColor245() { SetEntityColor(245); }
        [CommandMethod("246")] public void SetColor246() { SetEntityColor(246); }
        [CommandMethod("247")] public void SetColor247() { SetEntityColor(247); }
        [CommandMethod("248")] public void SetColor248() { SetEntityColor(248); }
        [CommandMethod("249")] public void SetColor249() { SetEntityColor(249); }
        [CommandMethod("250")] public void SetColor250() { SetEntityColor(250); }
        [CommandMethod("251")] public void SetColor251() { SetEntityColor(251); }
        [CommandMethod("252")] public void SetColor252() { SetEntityColor(252); }
        [CommandMethod("253")] public void SetColor253() { SetEntityColor(253); }
        [CommandMethod("254")] public void SetColor254() { SetEntityColor(254); }
        [CommandMethod("255")] public void SetColor255() { SetEntityColor(255); }

        // 跟随块颜色
        [CommandMethod("0")] public void SetColor0() { SetEntityColor(0); }

        //跟随图层颜色
        [CommandMethod("256")] public void SetColor256() { SetEntityColor(256); }

    }
}