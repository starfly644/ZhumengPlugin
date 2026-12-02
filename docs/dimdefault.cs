# --- 标注样式设置 ---
# --- 线 ---
style.Dimclrd  = Color.FromColorIndex(ColorMethod.ByLayer, 256); // 尺寸线颜色
style.Dimltype = db.ByLayerLinetype;    // 尺寸线线型（ByLayer 用 db.ByLayerLinetype）
style.Dimlwd   = LineWeight.ByLayer;    // 尺寸线线宽
style.Dimdle   = 0;                     // 超出标记
style.Dimdli   = 6;                     // 基线间距
style.Dimsd1   = false;                 // 隐藏尺寸线 1
style.Dimsd2   = false;                 // 隐藏尺寸线 2

style.Dimclre  = Color.FromColorIndex(ColorMethod.ByLayer, 256); // 尺寸界线颜色
style.Dimltex1 = db.ByLayerLinetype;    // 尺寸界线 1 线型
style.Dimltex2 = db.ByLayerLinetype;    // 尺寸界线 2 线型
style.Dimlwe   = LineWeight.ByLayer;    // 尺寸界线线宽
style.Dimse1   = false;                 // 隐藏尺寸界线 1
style.Dimse2   = false;                 // 隐藏尺寸界线 2
style.Dimexe   = 1.5;                   // 超出尺寸线
style.Dimexo   = 3;                     // 起点偏移量

# ------
# --- 符号和箭头 ---
// 箭头不写死：取自标注设置（ZMBZ）里的“第一个箭头 / 第二个箭头 / 引线箭头”
//   DimSettings.ArrowName / Arrow2Name / LeaderArrowName，空串 = 实心闭合
//   ResolveArrow：图中有该块就用；内置箭头自动生成；自定义块（如 YQTICK）图中没有时暂用建筑标记
ObjectId arrow1 = ResolveArrow(tr, db, settings.ArrowName);
ObjectId arrow2 = ResolveArrow(tr, db, settings.Arrow2Name);
style.Dimsah    = arrow1 != arrow2;     // 两个箭头不同时才分开设置
style.Dimblk    = arrow1;
style.Dimblk1   = arrow1;               // 第一个
style.Dimblk2   = arrow2;               // 第二个
style.Dimldrblk = ResolveArrow(tr, db, settings.LeaderArrowName); // 引线
style.Dimasz  = 1;                      // 箭头大小
style.Dimcen  = 1;                      // 圆心标记：0 无，正数 = 标记，负数 = 直线
style.Dimarcsym = 0;                    // 弧长符号：0 前缀，1 上方，2 无
style.Dimjogang = Math.PI / 4;          // 半径折弯角度，单位是弧度
# ------
# --- 文字 ---
style.Dimtxsty  = textStyleId;          // 文字样式（EnsureTextStyle 返回的 Id）
style.Dimclrt   = Color.FromColorIndex(ColorMethod.ByLayer, 256); // 文字颜色
style.Dimtfill  = 0;                    // 填充颜色：0 无，1 背景色，2 用 Dimtfillclr
style.Dimtxt    = 2.5;                  // 文字高度
style.Dimtfac   = 1;                    // 分数高度比例
style.Dimgap    = 0.5;                  // 从尺寸线偏移；写成负数就是“绘制文字边框”
style.Dimtad    = 1;                    // 垂直：0 居中，1 上，2 外部，3 JIS，4 下
style.Dimjust   = 0;                    // 水平：0 居中，1 靠第一条界线，2 靠第二条，3、4 在界线上方
style.Dimtxtdirection = false;          // 观察方向：false 从左到右
style.Dimtih    = false;                // 文字对齐：两个都 false = 与尺寸线对齐，
style.Dimtoh    = false;                //           两个都 true = 水平
# ------
# --- 调整 ---
style.Dimatfit = 3;                     // 0 文字和箭头，1 箭头，2 文字，3 文字或箭头（最佳效果）
style.Dimtix   = true;                  // 文字始终保持在尺寸界线之间（勾上后 Dimatfit 不起作用）
style.Dimsoxd  = false;                 // 若箭头不能放在尺寸界线内，则将其消除
style.Dimtmove = 2;                     // 文字位置：0 尺寸线旁边，1 上方带引线，2 上方不带引线
style.Annotative = AnnotativeStates.False; // 注释性
style.Dimscale = scale;                 // 全局比例：插件按比例写，不要改成固定值
style.Dimupt   = false;                 // 手动放置文字
style.Dimtofl  = true;                  // 在尺寸界线之间绘制尺寸线
# ------
# --- 主单位 ---
style.Dimlunit = 2;                     // 单位格式：2 小数
style.Dimdec   = 0;                     // 精度：0 = 整数
style.Dimdsep  = '.';                   // 小数分隔符（是 char）
style.Dimrnd   = 0;                     // 舍入
style.Dimpost  = "";                    // 前后缀：例如 "<>mm"，<> 代表测量值
style.Dimlfac  = 1;                     // 比例因子；写成负数 = “仅应用到布局标注”
style.Dimzin   = 8;                     // 消零：1 前导（值是 4），后续（值是 8），两个都勾就是 12
style.Dimaunit = 0;                     // 角度单位：0 十进制度数
style.Dimadec  = 1;                     // 角度精度：1 = 0.0
style.Dimazin  = 2;                     // 角度消零：1 前导，2 后续，3 两者
# ------