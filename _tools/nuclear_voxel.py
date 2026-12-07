"""核子反应炉体素复刻：用 RA2 原版 SHP 的单方向像素图（运行动画峰值帧）重建带颜色的体素模型。

不目测读像素。analyze 用颜色分割自动量出三塔 / 液面 / 红环的位置；nuclear_voxel_geo 按测量值在屏幕坐标系
（X 右、Y 上、Z 朝相机，单位 = 原图像素）里搭一个只提供深度的解析代理；nuclear_voxel_build 把代理实心化、
按原图前景裁剪、逐像素取色、挤出缺失细节、给背面补色；nuclear_voxel_out 把暴露面按同色合并，
写成 Unity 编辑器脚本（EGNuclearReactorVoxel）读的二进制并出预览图。

用法（仓库根，python -I 不把脚本目录加进搜索路径，所以入口里自己加）：
  python -I _tools/nuclear_voxel.py analyze   只做测量
  python -I _tools/nuclear_voxel.py align     代理轮廓与原版轮廓的叠加图（核对对齐）
  python -I _tools/nuclear_voxel.py build     重建 → 审核图（_candidates/nuclear-reactor/review/）
                                                + 源模型（EGAssets/Assets/NuclearReactorExternal/NuclearReactorVoxelQuads.bin）
  python -I _tools/nuclear_voxel.py mesh      只重建并写二进制，不出预览图（调试 Unity 侧时用）
  python -I _tools/nuclear_voxel.py sheet     Unity 出的正面审核图和原图并排（compare_unity.png）
  python -I _tools/nuclear_voxel.py game      Unity 按游戏相机出的图和原图拼图（compare_game.png）
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageSequence

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import nuclear_voxel_build as vb  # noqa: E402
import nuclear_voxel_out as vo  # noqa: E402
import nuclear_voxel_geo as geo  # noqa: E402

OUT = os.path.join(HERE, '..', '_candidates', 'nuclear-reactor', 'review')
REF = os.path.join('D:/temp/ra2ref', 'nreactor_active.webp')
FRAME = 1                         # 运行动画第 1 帧：绿光峰值，全图特征最全（第 9 帧起是受损态）
SCALE = 2.05 / 35.0               # 米 / 体素：塔顶外径 35 体素记作 2.05m，与线圈 / 光棱塔的包内尺度同量级
QUADS = os.path.join(HERE, 'EGAssets', 'Assets', 'NuclearReactorExternal', 'NuclearReactorVoxelQuads.bin')   # 源模型，对应线圈 / 光棱塔的 External 目录
VIEW_AZ = 30.0                     # 游戏相机相对家具正面偏多少度（正 = 偏向右侧）。家具不能转、视角不能转，
                                   # 所以只保留从这个方向看得到的面；家具的朝向由 mod 生成模型时设定，这个角度是我们定的
BG = (62, 70, 62)


def load():
    im = Image.open(REF)
    for i, f in enumerate(ImageSequence.Iterator(im)):
        if i == FRAME:
            a = np.array(f.convert('RGBA'))
    R, G, B = a[..., 0].astype(int), a[..., 1].astype(int), a[..., 2].astype(int)
    mag = (R > 150) & (B > 150) & (G < 70)                       # 游戏的阴影占位色，不属于建筑
    fg = (a[..., 3] > 128) & ~mag
    return a, fg, R, G, B


def components(mask):
    """4 邻域连通域（无 scipy，小规模够用）。返回 [(像素索引数组 x, y)]。"""
    rest = set(map(tuple, np.argwhere(mask)))
    comps = []
    while rest:
        seed = rest.pop()
        stack, pts = [seed], [seed]
        while stack:
            y, x = stack.pop()
            for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                q = (y + dy, x + dx)
                if q in rest:
                    rest.remove(q); stack.append(q); pts.append(q)
        p = np.array(pts)
        comps.append((p[:, 1], p[:, 0]))
    return sorted(comps, key=lambda c: -len(c[0]))


def dilate(mask, n=1):
    m = mask.copy()
    for _ in range(n):
        p = np.pad(m, 1)
        m = p[1:-1, 1:-1] | p[:-2, 1:-1] | p[2:, 1:-1] | p[1:-1, :-2] | p[1:-1, 2:]
    return m


def analyze():
    a, fg, R, G, B = load()
    brick = fg & (R > G + 20) & (R > B + 20) & ~((R > 230) & (G < 70))
    towers = []
    for x, y in components(dilate(brick, 3)):
        if len(x) < 300:
            continue
        sel = brick[y, x]
        x, y = x[sel], y[sel]
        ybot = np.percentile(y, 99.5)
        towers.append(dict(cx_top=np.median(x[y < y.min() + 6]), y_top=y.min(), x_bot=np.median(x[y > ybot - 4]),
                           y_bot=ybot, n=len(x), xmin=x.min(), xmax=x.max()))
    towers.sort(key=lambda t: t['y_top'])
    print('砖色塔身（按顶高排序）：')
    for t in towers:
        print('  顶 x=%6.1f y=%3d | 底 x=%6.1f y=%6.1f | 塔身高 %5.1f px | 像素 %5d | x 范围 %d-%d'
              % (t['cx_top'], t['y_top'], t['x_bot'], t['y_bot'], t['y_bot'] - t['y_top'], t['n'], t['xmin'], t['xmax']))
    liquid = fg & (G > B + 40) & (G >= 130) & (R >= 90) & (R < 235)
    print('黄绿液面块：')
    for x, y in components(dilate(liquid, 1)):
        if len(x) < 20:
            continue
        print('  质心 (%6.1f, %6.1f) 宽 %3d 高 %3d 像素 %4d' % (x.mean(), y.mean(), x.max() - x.min() + 1, y.max() - y.min() + 1, len(x)))
    red = fg & (R > 200) & (G < 70) & (B < 70)
    print('纯红块：')
    for x, y in components(dilate(red, 1)):
        if len(x) < 15:
            continue
        print('  质心 (%6.1f, %6.1f) 宽 %3d 高 %3d 像素 %4d | y 范围 %d-%d' % (x.mean(), y.mean(), x.max() - x.min() + 1, y.max() - y.min() + 1, len(x), y.min(), y.max()))
    ys, xs = np.where(fg)
    print('前景：x %d-%d  y %d-%d  像素 %d' % (xs.min(), xs.max(), ys.min(), ys.max(), fg.sum()))
    for y in range(ys.min(), ys.max() + 1, 4):
        row = np.where(fg[y])[0]
        print('   y=%3d  %s' % (y, ' '.join('%d-%d' % (s[0], s[-1]) for s in np.split(row, np.where(np.diff(row) != 1)[0] + 1))))


def align():
    """代理轮廓 vs 原版轮廓：白 = 都有，红 = 仅原版（靠挤出补），蓝 = 仅代理（会被原图前景裁掉）。"""
    a, fg, R, G, B = load()
    X, Y, Z = vb.grid()
    pm = vb.project(geo.build_proxy(X, Y, Z), fg.shape[1], fg.shape[0])
    inter = (pm & fg).sum()
    print('原版前景 %d  代理 %d  交集 %d  IoU %.3f  仅原版 %d  仅代理 %d'
          % (fg.sum(), pm.sum(), inter, inter / (pm | fg).sum(), (fg & ~pm).sum(), (pm & ~fg).sum()))
    k = 5
    img = Image.new('RGB', (fg.shape[1] * k, fg.shape[0] * k), BG)
    px = img.load()
    for y in range(fg.shape[0]):
        for x in range(fg.shape[1]):
            if pm[y, x] and fg[y, x]:
                c = (235, 235, 235)
            elif fg[y, x]:
                c = (235, 70, 60)
            elif pm[y, x]:
                c = (80, 130, 240)
            else:
                continue
            for dy in range(k):
                for dx in range(k):
                    px[x * k + dx, y * k + dy] = c
    os.makedirs(OUT, exist_ok=True)
    img.save(os.path.join(OUT, 'align.png'))
    print('->', os.path.normpath(os.path.join(OUT, 'align.png')))


def build(previews=True):
    a, fg, R, G, B = load()
    solid, color, has, lost = vb.reconstruct(fg, a[..., :3])
    print('取色体素 %d，射线没碰到代理的前景像素 %d（残留即丢弃）' % (has.sum(), lost.sum()))
    print('补色：%s' % vb.fill_colors(solid, color, has))
    print('实心体素 %d，暴露面 %d' % (solid.sum(), sum(m.sum() for m in vb.faces(solid))))
    os.makedirs(os.path.dirname(QUADS), exist_ok=True)
    vis = vo.visible_faces(solid, VIEW_AZ)
    print('玩家看得到的面 %d（其余删除）' % sum(m.sum() for m in vis))
    nf, nt = vo.write_mesh(QUADS, vo.merged(solid, color, vis), SCALE)
    print('网格：面 %d，三角形 %d -> %s' % (nf, nt, QUADS))
    if not previews:
        return
    os.makedirs(OUT, exist_ok=True)

    # 重建数据用原图的相机投回去，和原图并排（compare_front.png）：核对取色有没有错位。
    # 不叠加明暗——体素颜色里已经带着原版的光照。游戏里的实际观感看 Unity 出的图（compare_game.png）
    img, hit = vo.render(solid, color, 0, 0, 276 * 3, 188 * 3, 3.0, True)
    front = np.array(Image.new('RGB', (276 * 3, 188 * 3), BG))
    front[hit] = img[hit]
    board([[tile(original().resize((276 * 3, 188 * 3), Image.NEAREST), 564, 'RA2 original'),
            tile(Image.fromarray(front), 564, 'rebuilt voxels, same camera')]], 'compare_front.png')


def original():
    """原图帧铺到背景上（276×188）。"""
    a = load()[0]
    im = Image.new('RGB', (276, 188), BG)
    im.paste(Image.fromarray(a[..., :3]), (0, 0), Image.fromarray(a[..., 3]))
    return im


def tile(im, h, label=''):
    """铺背景、裁到内容外加边距、缩放到高 h，左上角写标签。"""
    if im.mode == 'RGBA':
        bg = Image.new('RGB', im.size, BG)
        bg.paste(im, (0, 0), im)
        x0, y0, x1, y1 = im.split()[3].getbbox()
        im = bg.crop((max(0, x0 - 12), max(0, y0 - 12), min(im.width, x1 + 12), min(im.height, y1 + 12)))
    im = im.resize((max(1, round(im.width * h / im.height)), h), Image.LANCZOS)
    d = ImageDraw.Draw(im)
    d.rectangle([0, 0, 6 + 6 * len(label), 16], fill=(24, 24, 24))
    d.text((3, 2), label, fill=(255, 230, 120))
    return im


def board(rows, name):
    """把几行图拼成一张：rows 是每行的图列表，行内、行间各留 16px。"""
    w = max(sum(t.width for t in r) + 16 * (len(r) - 1) for r in rows)
    h = sum(r[0].height for r in rows) + 16 * (len(rows) - 1)
    out = Image.new('RGB', (w, h), (24, 24, 24))
    y = 0
    for r in rows:
        x = 0
        for t in r:
            out.paste(t, (x, y))
            x += t.width + 16
        y += r[0].height + 16
    out.save(os.path.join(OUT, name))
    print('->', os.path.normpath(os.path.join(OUT, name)), out.size)


def sheet():
    """Unity 出的正面审核图（EGNuclearReactorVoxel.Review，与原图同俯角）和原图并排：compare_unity.png。"""
    board([[tile(original(), 564, 'RA2 original'),
            tile(Image.open(os.path.join(OUT, 'unity_front.png')), 564, 'Unity front')]], 'compare_unity.png')


def game_sheet():
    """Unity 按游戏相机出的图（EGNuclearReactorVoxel.GameView）和原图拼成一张：compare_game.png。
    上排：原图 | 主视角（相机偏右 30°，可见性删面就是按它做的）；下排：偏右 15° | 偏右 45°，都在可见范围内。"""
    def shot(name, h, label):
        return tile(Image.open(os.path.join(OUT, name)).convert('RGBA'), h, label)
    board([[tile(original(), 520, 'RA2 original'), shot('game_right30.png', 520, 'in-game view: camera right-front 30 (chosen)')],
           [shot('game_right15.png', 430, 'right-front 15'), shot('game_right45.png', 430, 'right-front 45')]], 'compare_game.png')


if __name__ == '__main__':
    cmds = {'analyze': analyze, 'align': align, 'build': build, 'mesh': lambda: build(previews=False),
            'sheet': sheet, 'game': game_sheet}
    cmds[sys.argv[1] if len(sys.argv) > 1 else 'analyze']()
