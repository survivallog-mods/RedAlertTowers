"""核子反应炉体素复刻（三）：输出——暴露面按同色合并、给 Unity 的二进制、离线预览渲染。"""
import numpy as np

import nuclear_voxel_build as vb

X0, Y0, Z0 = vb.X0, vb.Y0, vb.Z0
NX, NY, NZ = vb.NX, vb.NY, vb.NZ


def rectangles(mask):
    """2D 掩码的贪心矩形合并：返回 [(行, 列, 宽, 高)]。"""
    used = np.zeros_like(mask)
    res = []
    for i in range(mask.shape[0]):
        for j in np.where(mask[i] & ~used[i])[0]:
            if used[i, j]:
                continue
            w = 1
            while j + w < mask.shape[1] and mask[i, j + w] and not used[i, j + w]:
                w += 1
            h = 1
            while i + h < mask.shape[0] and mask[i + h, j:j + w].all() and not used[i + h, j:j + w].any():
                h += 1
            used[i:i + h, j:j + w] = True
            res.append((i, j, w, h))
    return res


def visible_faces(solid, cam_az, span=46.0, elev=(8.5, 71.5), n=5):
    """固定视角下逐个暴露面判断玩家看不看得到，返回保留下来的暴露面掩码（与 faces() 同结构；底面全 False）。

    游戏相机不能转、家具不能转，所以每个面只可能从一组方向被看到：相机相对家具正面偏 cam_az 度（正值 = 偏向右侧），
    透视再带来 ±span 的偏移（家具在屏幕边缘、自身各点离相机远近不同），仰角在 elev 范围内。
    面背向这些方向的、或者朝向对了但被别的体素挡住的，都删——删掉的只是玩家永远看不到的面，可见的画面不变。"""
    keep = []
    for d, m in zip(vb.DIRS, vb.faces(solid)):
        vis = np.zeros_like(m)
        keep.append(vis)
        if not m.any() or d == (0, -1, 0):
            continue
        nrm = np.array(d, float)
        rays = []
        for az in np.linspace(cam_az - span, cam_az + span, n):
            for el in np.linspace(elev[0], elev[1], n):
                u = np.array([np.cos(np.radians(el)) * np.cos(np.radians(90 - az)), np.sin(np.radians(el)),
                              np.cos(np.radians(el)) * np.sin(np.radians(90 - az))])      # 指向相机的方向；+Z 是家具正面
                if nrm @ u > 0.05:
                    rays.append((nrm @ u, u))
        for _, u in sorted(rays, key=lambda r: -r[0]):          # 先测最正对相机的方向：多数面一次就通过，剩下的才细查
            idx = np.argwhere(m & ~vis)
            if len(idx) == 0:
                break
            p = idx + 0.5 * nrm                                    # 射线起点在面上（体素中心在整数格点）
            blocked = np.zeros(len(idx), bool)
            alive = np.ones(len(idx), bool)
            t = 0.25
            while alive.any() and t < 330:
                q = np.rint(p[alive] + u * t).astype(int)
                inb = np.all((q >= 0) & (q < np.array(solid.shape)), axis=1)
                hit = np.zeros(len(q), bool)
                hit[inb] = solid[q[inb, 0], q[inb, 1], q[inb, 2]]
                settled = hit | ~inb                                # 撞到体素 = 被挡；走出网格 = 没被挡
                ai = np.where(alive)[0]
                blocked[ai[settled]] = hit[settled]
                alive[ai[settled]] = False
                t += 0.5
            vis[idx[~blocked, 0], idx[~blocked, 1], idx[~blocked, 2]] = True
    return keep


def merged(solid, color, keep=None):
    """暴露面按「同朝向、同层、同色」做贪心矩形合并，贴地的底面不要。keep 给定时只合并这里面（可见性删面之后）。

    返回列表 [(法向轴, 法向符号, 层, 面内两轴 (u, v), 角点 (iu, iv), 尺寸 (沿 u, 沿 v), 顶点绕序, 颜色)]，
    角点与尺寸都是体素索引。绕序为 True 时顶点按「先沿 u」排（(0,0)(su,0)(su,sv)(0,sv)），叉积指向 eu × ev；
    为 False 时按「先沿 v」排，叉积反过来。"""
    out = []
    for d, m in zip(vb.DIRS, vb.faces(solid) if keep is None else keep):
        if d == (0, -1, 0):
            continue
        a = [ax for ax in range(3) if d[ax] != 0][0]
        u, v = [ax for ax in range(3) if ax != a]
        inward = np.cross(np.eye(3)[u], np.eye(3)[v])[a] * d[a] < 0        # 「先沿 u」排时叉积是否已经指向内侧
        for layer in range(solid.shape[a]):
            plane = np.take(m, layer, axis=a)
            if not plane.any():
                continue
            colp = np.take(color, layer, axis=a)
            keys = colp.astype(np.int64) @ np.array([65536, 256, 1])
            for key in np.unique(keys[plane]):
                for i, j, w, h in rectangles(plane & (keys == key)):     # rectangles 的 (宽, 高) 是按 (列, 行) 数的
                    out.append((a, d[a], layer, (u, v), (i, j), (h, w), inward, tuple(int(c) for c in colp[i, j])))
    return out


def srgb_to_linear(c):
    """sRGB 的 0~255 颜色 → 线性空间的 0~255。Unity 把顶点色当线性值用，输出到屏幕时再编码回 sRGB；
    原图颜色是 sRGB，不先转的话游戏里会整体提亮一层。"""
    s = np.asarray(c, dtype=np.float64) / 255.0
    return np.rint(np.where(s <= 0.04045, s / 12.92, ((s + 0.055) / 1.055) ** 2.4) * 255).astype(np.uint8)


def write_mesh(path, quads, scale):
    """合并后的面写成 Unity 编辑器脚本读的二进制：'NRVX' + uint32 面数，然后每个面 4 个顶点
    （float32 x y z + uint8 r g b a，颜色已转线性空间），三角形固定 (0,1,2)(0,2,3)。
    顶点色要硬边，面之间不共享顶点。

    坐标从重建用的屏幕系（右手系：X 右、Y 上、Z 朝相机）转到 Unity 局部系——绕 Y 转 180°（x 取反），
    正面朝 +Z、地面 y=0，与线圈 / 光棱塔的约定一致。Unity 以「叉积 (v1-v0)×(v2-v0) 指向面外侧」为正面；
    x 取反会把手性翻过来，叉积方向随之反向，所以这里让顶点顺序满足「在屏幕系里叉积指向内侧」，到 Unity 里正好朝外。"""
    origin = np.array([X0, Y0 + 0.5, Z0], float)                # 最低体素的底面落在 y=0
    verts = np.empty((len(quads), 4), dtype=[('p', '<f4', 3), ('c', 'u1', 4)])
    for n, (a, sign, layer, (u, v), (iu, iv), (su, sv), inward, c) in enumerate(quads):
        base = origin + np.eye(3)[a] * (layer + 0.5 * sign)
        eu, ev = np.eye(3)[u], np.eye(3)[v]
        for k, (du, dv) in enumerate(((0, 0), (su, 0), (su, sv), (0, sv)) if inward else ((0, 0), (0, sv), (su, sv), (su, 0))):
            p = (base + eu * (iu - 0.5 + du) + ev * (iv - 0.5 + dv)) * scale
            verts[n, k] = ((-p[0], p[1], p[2]), tuple(srgb_to_linear(c)) + (255,))
    with open(path, 'wb') as f:
        f.write(b'NRVX' + np.array([len(quads)], '<u4').tobytes())
        f.write(verts.tobytes())
    return len(quads), len(quads) * 2


def render(solid, color, yaw, pitch, w, h, ppv=4.0, aniso=False):
    """正交光线步进出预览，不叠加明暗（体素颜色里已经带着原版的光照）。返回 (rgb, 是否命中)。

    yaw=0 且 aniso=True 时就是原图的相机（水平 1 体素 = 1 像素，竖直按俯角压缩），每个输出像素与原图像素一一对应。"""
    k = vb.geo.K if aniso else np.tan(np.radians(pitch))
    n = np.sqrt(1 + k * k)
    cy_, sy_ = np.cos(np.radians(yaw)), np.sin(np.radians(yaw))
    right = np.array([cy_, 0, -sy_])
    fwd = np.array([-sy_, -k, -cy_]) / n                             # 指向远离相机
    up = np.cross(right, fwd)
    rx = (np.arange(w) + 0.5 - w / 2) / ppv
    uy = -(np.arange(h) + 0.5 - h / 2) / ppv / (n if aniso else 1)
    if aniso:                                                        # 输出像素 3p+1 ↔ 原图像素 p：重心 x=CX、地面线 y=TY
        base = np.array([w / (2 * ppv) - vb.geo.CX - 0.5, vb.geo.TY - h / (2 * ppv) + 0.5, 0.0])
    else:
        idx = np.argwhere(solid)
        base = (idx.min(0) + idx.max(0)) * 0.5 + [X0, Y0, Z0]
    ox = base[0] + right[0] * rx[None, :] + up[0] * uy[:, None]
    oy = base[1] + right[1] * rx[None, :] + up[1] * uy[:, None]
    oz = base[2] + right[2] * rx[None, :] + up[2] * uy[:, None]
    img = np.zeros((h, w, 3))
    hit = np.zeros((h, w), bool)
    for t in np.arange(-300, 300, 0.5):                              # t 从小到大 = 从相机一侧往后走
        i = np.rint(ox + fwd[0] * t).astype(int) - X0
        j = np.rint(oy + fwd[1] * t).astype(int) - Y0
        kk = np.rint(oz + fwd[2] * t).astype(int) - Z0
        ok = ~hit & (i >= 0) & (i < NX) & (j >= 0) & (j < NY) & (kk >= 0) & (kk < NZ)
        rows, cols = np.where(ok)
        s = solid[i[rows, cols], j[rows, cols], kk[rows, cols]]
        r_, c_ = rows[s], cols[s]
        img[r_, c_] = color[i[r_, c_], j[r_, c_], kk[r_, c_]]
        hit[r_, c_] = True
    return np.clip(img, 0, 255).astype(np.uint8), hit
