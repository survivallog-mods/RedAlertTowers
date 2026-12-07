"""核子反应炉体素复刻（二）：代理实心化 → 按原图前景裁剪 → 逐像素射线取色 → 挤出缺失细节 → 背面补色。

体素中心取整数坐标（单位 = 像素），索引 (i, j, k) ↔ 坐标 (X[i], Y[j], Z[k])；每个体素在正视图里恰好投影到一个像素，
所以「正面可见的体素」与「原图前景像素」一一对应，颜色直接取该像素。
"""
import numpy as np

import nuclear_voxel_geo as geo

X0, NX = -100, 200
Y0, NY = 0, 72
Z0, NZ = -110, 200
DIRS = ((1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, 1, 0), (0, -1, 0))


def grid():
    return np.arange(X0, X0 + NX), np.arange(Y0, Y0 + NY), np.arange(Z0, Z0 + NZ)


def pixel_x():
    """体素 i → 像素 x（数组；越界的用掩码挡）。"""
    return grid()[0] + int(round(geo.CX))


def project(solid, w, h):
    """体素集合的正投影 (h, w)：任意深度上有体素即为 True。"""
    _, _, Z = grid()
    full = np.zeros((h, NX), bool)                              # 列 = 体素 i
    for k in range(NZ):
        rows = np.rint(geo.TY - np.arange(h) + geo.K * Z[k]).astype(int) - Y0      # 每个像素行在这一层的 j
        ok = np.where((rows >= 0) & (rows < NY))[0]
        full[ok] |= solid[:, rows[ok], k].T                     # 像素行 py 在这一层的体素是 (所有 i, rows[py], k)
    out = np.zeros((h, w), bool)                                # 像素 x ↔ 体素 i = x - round(CX) - X0
    xs = np.arange(w) - int(round(geo.CX)) - X0
    inx = (xs >= 0) & (xs < NX)
    out[:, inx] = full[:, xs[inx]]
    return out


def reconstruct(fg, rgb):
    """返回 (solid, color, has, lost)：实心体素、体素颜色、是否取到原图颜色、没救回来的前景像素。"""
    X, Y, Z = grid()
    solid = geo.build_proxy(X, Y, Z)
    vx = pixel_x()
    inx = (vx >= 0) & (vx < fg.shape[1])
    keep = np.zeros(solid.shape, bool)
    for k in range(NZ):                                          # 投影落在背景上的体素不要：原版轮廓说了算
        rows = geo.TY - Y + geo.K * Z[k]                         # 每个 j 的像素 y（连续）
        ok = (rows >= -0.5) & (rows < fg.shape[0] - 0.5)
        col = np.zeros((int(ok.sum()), NX), bool)
        col[:, inx] = fg[np.rint(rows[ok]).astype(int)][:, vx[inx]]
        keep[:, ok, k] = col.T

    solid &= keep
    py, px = np.where(fg)
    xi = px - int(round(geo.CX)) - X0
    color = np.zeros(solid.shape + (3,), np.uint8)
    has = np.zeros(solid.shape, bool)
    done = np.zeros(len(px), bool)
    vox = np.full(fg.shape + (3,), -1, int)                      # 每个前景像素安置到的体素索引
    for k in range(NZ - 1, -1, -1):                              # Z 从近到远：每个像素只认第一个体素
        j = np.rint(geo.TY - py + geo.K * Z[k]).astype(int) - Y0
        cand = np.where(~done & (j >= 0) & (j < NY))[0]
        hit = cand[solid[xi[cand], j[cand], k]]
        color[xi[hit], j[hit], k] = rgb[py[hit], px[hit]]
        has[xi[hit], j[hit], k] = True
        vox[py[hit], px[hit]] = np.stack([xi[hit], j[hit], np.full(len(hit), k)], 1)
        done[hit] = True

    # 挤出：射线没碰到代理的前景像素（顶沿小竖杆、法兰等代理没有的细节），借相邻已安置像素的深度贴到主体上；
    # 新体素与锚体素是边相邻，中间再补一个拐角体素让它们面相连
    for _ in range(60):
        todo = fg & (vox[..., 0] < 0)
        if not todo.any():
            break
        grown = False
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            nb = np.roll(vox, (-dy, -dx), axis=(0, 1))
            ok = todo & (nb[..., 0] >= 0)
            if not ok.any():
                continue
            ys, xs = np.where(ok)
            a = nb[ys, xs]
            jc = np.rint(geo.TY - ys + geo.K * Z[a[:, 2]]).astype(int) - Y0
            ic = np.rint(xs - geo.CX).astype(int) - X0
            good = (jc >= 0) & (jc < NY)
            ys, xs, a, ic, jc = ys[good], xs[good], a[good], ic[good], jc[good]

            def put(ii, jj, kk, py_, px_):                    # 空位才放，涂上该前景像素的颜色
                empty = ~solid[ii, jj, kk]
                color[ii[empty], jj[empty], kk[empty]] = rgb[py_[empty], px_[empty]]
                has[ii[empty], jj[empty], kk[empty]] = True
                solid[ii[empty], jj[empty], kk[empty]] = True

            put(ic, jc, a[:, 2], ys, xs)                      # 新体素：在这个像素自己的射线上
            cy = np.rint(geo.TY - (Y0 + jc) + geo.K * Z[a[:, 2]]).astype(int)     # 拐角体素：只在自己的投影像素也是前景时才补，
            cx = X0 + a[:, 0] + int(round(geo.CX))                             # 否则会在背景处多出一块并挡住前面的体素
            g2 = (cy >= 0) & (cy < fg.shape[0]) & (cx >= 0) & (cx < fg.shape[1])
            g2[g2] &= fg[cy[g2], cx[g2]]
            put(a[g2, 0], jc[g2], a[g2, 2], ys[g2], xs[g2])
            vox[ys, xs] = np.stack([ic, jc, a[:, 2]], 1)
            grown = True
        if not grown:
            break
    return solid, color, has, fg & (vox[..., 0] < 0)


def fill_colors(solid, color, has):
    """给没取到原图颜色的表面体素（侧面 / 背面）补色，原地改 color / has，返回各种补法的体素数。

    塔、红环、堆芯都是旋转体，正面（方位角 0~180°，朝相机）只看得到一半；另一半按「同一旋转轴、同一高度、
    半径相近的环」补，依次尝试：
      前后镜像  背面的位置抄正面同高度、同半径处（方位角取反）——竖肋这样延续到背面；
      左右镜像  正面里被挡住的位置抄另一侧（方位角关于 90° 翻转）；
      环向最近  侧面实在没有可镜像的，取环上方位角最近的。
    原图里的黑色描边不拿来当源（否则背面会拖出一大片黑），最后实在没得借才用它。
    基座板和塔下平台的外露部分例外：正视图里几乎全被塔挡住，环上没有原图颜色可借，统一补成基座的灰色。
    还剩的零星体素沿表面扩散兜底。只补表面体素：实心内部的颜色不输出。"""
    X, Y, Z = grid()
    orig = has.copy()
    shell = np.zeros(solid.shape, bool)
    for m in faces(solid):
        shell |= m

    def polar(idx):
        """体素索引 (n,3) → (类别, 方位角, 半径)。三座塔造型相同，共用一套相对各自塔心的极坐标（类别 0）：
        被挡住的那座塔能借到另外两座的颜色。红环 / 堆芯用重心（类别 1）。"""
        px_, pz_ = X[idx[:, 0]], Z[idx[:, 2]]
        dt = np.stack([np.hypot(px_ - cx, pz_ - cz) for cx, cz in geo.TOWERS])
        rt, near = dt.min(0), dt.argmin(0)
        tower = rt <= geo.PLINTH_R + 1.5
        ang_t = np.arctan2(pz_ - geo.TOWER_Z[near], px_ - geo.TOWER_X[near])
        return (np.where(tower, 0, 1), np.where(tower, ang_t, np.arctan2(pz_, px_)),
                np.where(tower, rt, np.hypot(px_, pz_)))

    src, dst = np.argwhere(shell & orig), np.argwhere(shell & ~orig)

    # 基座：低层里、裙沿 / 堆芯筒 / 泵站罐之外的部分。主色取可见部分中灰色系（三通道接近）的中位数
    rt = np.min(np.stack([np.hypot(X[dst[:, 0]] - cx, Z[dst[:, 2]] - cz) for cx, cz in geo.TOWERS]), axis=0)
    plate = (Y[dst[:, 1]] <= geo.PLINTH_H) & (rt > np.interp(Y[dst[:, 1]], geo.PROFILE_H, geo.PROFILE_R) + 1.5) \
        & (np.hypot(X[dst[:, 0]], Z[dst[:, 2]]) > geo.CORE_R + 1.5) \
        & np.all([np.hypot(X[dst[:, 0]] - 19.0 * sx, Z[dst[:, 2]] - 33.0) > 9.5 for sx in (-1, 1)], axis=0)
    low = color[shell & orig & (Y[None, :, None] <= geo.PLINTH_H)].astype(int)
    grey = low[low.max(1) - low.min(1) < 40]
    base = np.median(grey, axis=0) if len(grey) else np.array([102, 102, 102])
    color[dst[plate, 0], dst[plate, 1], dst[plate, 2]] = base.astype(np.uint8)
    has[dst[plate, 0], dst[plate, 1], dst[plate, 2]] = True
    dst = dst[~plate]

    ns, As, Rs = polar(src)
    nd, Ad, Rd = polar(dst)
    dark = color[src[:, 0], src[:, 1], src[:, 2]].max(1) < 40                # 近黑的源：描边 / 阴影
    new = np.full((len(dst), 3), -1, int)
    how = np.zeros(len(dst), int)                                            # 1 = 前后镜像 2 = 左右镜像 3 = 环向最近 4 = 只能借近黑的
    for axis, y in set(zip(nd.tolist(), dst[:, 1].tolist())):                # 每个（旋转轴, 高度层）的环各自补
        si = np.where((ns == axis) & (src[:, 1] == y))[0]
        di = np.where((nd == axis) & (dst[:, 1] == y))[0]
        if len(si) == 0 or len(di) == 0:
            continue
        same = np.abs(Rd[di][:, None] - Rs[si][None, :]) <= 3.0              # 半径相近才算同一个面
        front = np.abs(np.angle(np.exp(1j * (-Ad[di][:, None] - As[si][None, :]))))
        mirror = np.abs(np.angle(np.exp(1j * (np.pi - Ad[di][:, None] - As[si][None, :]))))
        ring = np.abs(np.angle(np.exp(1j * (Ad[di][:, None] - As[si][None, :]))))
        for stage, ok_src, key, limit in ((1, ~dark[si], front, 0.5), (2, ~dark[si], mirror, 0.5),
                                          (3, ~dark[si], ring, np.inf), (4, np.ones(len(si), bool), ring, np.inf)):
            cand = same & ok_src[None, :] & (key <= limit)
            todo = new[di, 0] < 0
            pick = np.where(cand, key, np.inf).argmin(1)
            hit = todo & cand[np.arange(len(di)), pick]
            new[di[hit]] = src[si[pick[hit]]]
            how[di[hit]] = stage
    got = new[:, 0] >= 0
    color[dst[got, 0], dst[got, 1], dst[got, 2]] = color[new[got, 0], new[got, 1], new[got, 2]]
    has[dst[got, 0], dst[got, 1], dst[got, 2]] = True
    stat = dict(base=int(plate.sum()), front=int((how == 1).sum()), mirror=int((how == 2).sum()),
                ring=int((how == 3).sum()), dark=int((how == 4).sum()))

    before = int(has.sum())
    for use_dark in (False, True):                                           # 兜底：沿表面扩散；最后才允许拿近黑的描边当源
        for _ in range(500):
            p = np.argwhere(shell & ~has)
            if len(p) == 0:
                break
            progressed = False
            for d in DIRS:
                q = p + np.array(d)
                ok = np.all((q >= 0) & (q < np.array(solid.shape)), axis=1) & shell[np.clip(q[:, 0], 0, NX - 1), np.clip(q[:, 1], 0, NY - 1), np.clip(q[:, 2], 0, NZ - 1)]
                p, q = p[ok], q[ok]
                m = has[q[:, 0], q[:, 1], q[:, 2]] & (use_dark | (color[q[:, 0], q[:, 1], q[:, 2]].max(1) >= 40))
                progressed |= bool(m.any())
                color[p[m, 0], p[m, 1], p[m, 2]] = color[q[m, 0], q[m, 1], q[m, 2]]
                has[p[m, 0], p[m, 1], p[m, 2]] = True
                p = p[~m]
            if not progressed:
                break
    stat['spread'] = int(has.sum()) - before
    return stat


def faces(solid):
    """6 个朝向的暴露面掩码。"""
    pad = np.pad(solid, 1)
    return [solid & ~pad[1 + d[0]:1 + d[0] + NX, 1 + d[1]:1 + d[1] + NY, 1 + d[2]:1 + d[2] + NZ] for d in DIRS]
