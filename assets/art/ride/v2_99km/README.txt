《开始懂了》骑行阶段最终美术素材包 (Godot-Ready v3 Final)
==========================================================

一、核心设定与彩蛋核对
- 主角：陆洵（保留短碎黑发、无眼镜、白色有线耳机、挂颈银色卡祖笛，复古温暖透明水彩画风）
- 穿搭：暖灰褐立领短款翻毛皮/工装夹克 + 浅燕麦内搭 + 做旧深棕帆布斜挎邮差包 + 深靛蓝直筒牛仔裤 + 黑色系带马丁靴 + 露指黑色战术骑行手套
- 邮差包专属艺术印章：
    Every Mile, Still You.
    HH & QMJ · 99
- 载具：黑色复古巡航摩托车（泪滴油箱、圆头灯、辐条轮、复古头盔）
- 路线与里程：全程 99 公里（化名“临江”，不出现任何真实地名），路牌依次为 68 km / 35 km / 12 km，里程碑为 S211 / 99。

二、文件清单与 Godot 接入建议
1. 立绘与特写
   - moto_outfit_front_hd.png       : 高清全身正面立绘
   - bag_easter_egg_closeup.png     : 邮差包艺术印章高清特写

2. 角色与摩托车动画件（均已做暗色背景发丝去白边处理）
   - rider_moto_hd.png              : 完整骑行静态参考件
   - rider_moto_body_f1.png         : 骑行车身帧 1（已镂空前后轮，供独立旋转车轮挂载）
   - rider_moto_body_f2.png         : 骑行车身帧 2（微妙风动，建议与 f1 以 4~6 FPS 循环播放并配合 ±1.5px 车身微震）
   - moto_wheel.png                 : 360° 独立旋转辐条车轮（挂在车身 Node2D 下方前后轮轴位置，根据车速 rotation += speed * delta）
   - pusher_moto_f1.png / f2 / f3   : 3 帧推车步行循环（建议 4~5 FPS，顺序 f1 -> f2 -> f3 -> f2 循环）
   - headlight_glow.png             : 柔和羽化暖光车灯锥（CanvasItemMaterial -> Blend Mode: Add 或 Screen，雨夜/黄昏阶段开启）

3. 1080p 背景与无缝滚动路面（视差卷轴）
   - backdrop_morning_1080p.jpg     : 晨光远景 1920x1080
   - backdrop_rain_1080p.jpg        : 阵雨远景 1920x1080
   - backdrop_dusk_1080p.jpg        : 黄昏远景 1920x1080
   - road_strip_morning_1080p.png   : 1920px 宽无缝水平平铺柏油路面（晨光）
   - road_strip_rain_1080p.png      : 1920px 宽无缝水平平铺湿润路面（阵雨）
   - road_strip_dusk_1080p.png      : 1920px 宽无缝水平平铺暖色路面（黄昏）
   - rain_overlay.png               : 透明水彩斜雨丝图层（可两层错速斜向下循环移动）

4. 路边道具与环境细节
   - sign_linjiang_68km.png         : 临江 68 km 透视路牌（带底座草丛）
   - sign_linjiang_35km.png         : 临江 35 km 透视路牌（带底座草丛）
   - sign_linjiang_12km.png         : 临江 12 km 透视路牌（带底座草丛）
   - prop_roadside_shop.png         : 省道乡间小卖部剪影建筑
   - prop_milestone.png             : 经典中国省道石质里程碑（S211 / 99）
   - puddle_morning.png / rain / dusk : 三时段匹配色调路面水洼

5. 实机效果预览与总览图
   - preview_morning_1080p.png      : 1920x1080 晨光骑行实机效果图
   - preview_rain_1080p.png         : 1920x1080 阵雨骑行实机效果图
   - preview_dusk_1080p.png         : 1920x1080 黄昏推车实机效果图
   - final_pack_sheet.png           : 全素材总览图
