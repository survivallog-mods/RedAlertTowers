"""核子反应炉体素复刻（一）：从原版 SHP 单方向像素图自动测量，并在屏幕坐标系里搭只提供深度的解析代理。

屏幕坐标系：X 右、Y 上、Z 朝相机，单位 = 原图像素；地面 Y=0，原点在三座冷却塔的重心。正交投影：
  sx = CX + X，sy = TY - Y + K * Z（K = 俯角正弦，原版约 0.5）。
所有尺寸来自 nuclear_voxel.py analyze 的测量（颜色分割，不目测）。代理只决定「每个像素大概在多深」和背面形状，
正面颜色完全由原图决定，所以代理允许粗糙。
"""
import numpy as np

K = 0.5                     # 俯角 30°：三塔顶面的屏幕高差 / 深度差实测 0.42~0.54
CX = 152.6                  # 三塔重心（也是红环中心）的屏幕 x
Y_TOP = 58.0                # 塔顶沿顶面离地高度
TY = 93.9 + Y_TOP           # 地面线（X 轴）的屏幕 y：三塔顶面中心的屏幕 y 平均为 93.9

TOWER_R = 58.2              # 三塔重心距
TOWER_ANGLES = (132.8, 13.1, 252.7)        # 左前 / 右前 / 后，由三塔顶面液面质心解出（两两相差 120°）
TOWERS = [(TOWER_R * np.cos(np.radians(a)), TOWER_R * np.sin(np.radians(a))) for a in TOWER_ANGLES]
TOWER_X, TOWER_Z = np.array([t[0] for t in TOWERS]), np.array([t[1] for t in TOWERS])

# 塔身半径随高度（离地 px）：顶沿外突、颈部收细、向下外扩成落地的喇叭。后塔与右前塔的轮廓实测吻合
PROFILE_H = (0, 2, 6, 10, 14, 17, 20, 23, 26, 30, 34, 38, 42, 46, 50, 53)
PROFILE_R = (37, 37, 36.5, 33, 29.5, 26, 23.5, 21, 20, 19.5, 17.5, 16, 15, 14.3, 14.3, 14.8)
RIM_RO, RIM_RI, RIM_H0 = 17.5, 14.5, 53.0  # 顶沿环：外径 35、壁厚 3，从 h=53 到顶面
COOLANT_Y = 55.5                            # 顶口内液面

RING_RO, RING_RI, RING_H0, RING_H1, POOL_Y = 23.0, 14.5, 24.0, 34.0, 29.0   # 红环与环内液面
CORE_R = 17.5                                                              # 堆芯筒半径
SLAB_R, SLAB_H, PLINTH_R, PLINTH_H = 58.0, 3.0, 39.0, 5.0                  # 基座大板 / 塔下平台
PIPE_R = 3.5                                                               # 弯管半径（管宽 7px）


def bezier(a, b, c, d, n=28):
    t = np.linspace(0, 1, n)[:, None]
    return (1 - t) ** 3 * a + 3 * (1 - t) ** 2 * t * b + 3 * (1 - t) * t ** 2 * c + t ** 3 * d


def solid(X, Y, Z):
    """解析代理的实心测试。X/Y/Z 为可广播数组，形状分别为 (nx,1,1) (1,ny,1) (1,1,nz)。"""
    Xf, Yf, Zf = X[:, None, None], Y[None, :, None], Z[None, None, :]
    out = np.zeros(np.broadcast(Xf, Yf, Zf).shape, bool)

    def radius(cx, cz):
        return np.sqrt((X[:, None] - cx) ** 2 + (Z[None, :] - cz) ** 2)[:, None, :]      # (nx,1,nz)

    r_at = lambda r, h: r <= np.interp(h, PROFILE_H, PROFILE_R) - 0.35
    ring = lambda r, ri, ro, h0, h1: (r >= ri) & (r <= ro) & (h > h0 - 0.5) & (h <= h1 + 0.5)
    h = Yf
    for cx, cz in TOWERS:
        r = radius(cx, cz)
        out |= r_at(r, h) & (h >= -0.5) & (h <= RIM_H0)                   # 塔身（内部实心）
        out |= ring(r, RIM_RI, RIM_RO, RIM_H0, Y_TOP)                     # 顶沿环
        out |= (r < RIM_RI) & (h > RIM_H0) & (h <= COOLANT_Y + 0.5)       # 顶口内液面以下
        out |= (r <= PLINTH_R) & (h >= -0.5) & (h <= PLINTH_H)            # 塔下平台
    r0 = radius(0.0, 0.0)
    out |= (r0 <= CORE_R) & (h >= -0.5) & (h <= RING_H0)                  # 堆芯筒
    out |= ring(r0, RING_RI, RING_RO, RING_H0, RING_H1)                   # 红环
    out |= (r0 < RING_RI) & (h > RING_H0) & (h <= POOL_Y + 0.5)           # 环内液面以下
    out |= (r0 <= SLAB_R) & (h >= -0.5) & (h <= SLAB_H)                   # 基座大板
    return out


def pipe_curves():
    """每塔两根弯管：从塔身内上侧（朝重心方向）拱到红环上方，下插环内。返回采样点列表。"""
    pts = []
    for cx, cz in TOWERS:
        t = np.array([cx, 0.0, cz])
        d = -t / np.linalg.norm(t)                       # 指向重心
        side = np.array([-d[2], 0.0, d[0]])
        for s in (-1, 1):
            off = side * (5.0 * s)
            p0 = t + d * 15.0 + off + np.array([0.0, 42.0, 0.0])
            p1 = t + d * 9.0 + off * 1.2 + np.array([0.0, 52.0, 0.0])
            p2 = d * 10.0 + off * 1.6 + np.array([0.0, 50.0, 0.0])
            p3 = d * 8.0 + off * 1.8 + np.array([0.0, 36.0, 0.0])
            pts.append(bezier(p0, p1, p2, p3))
    return pts


def paint_pipes(out, X, Y, Z):
    """把弯管写成实心体素：逐采样点做小球（管半径），在包围盒内计算。"""
    Xf, Yf, Zf = X[:, None, None], Y[None, :, None], Z[None, None, :]
    for curve in pipe_curves():
        for p in curve[::2]:
            x0, x1 = np.searchsorted(X, [p[0] - PIPE_R - 1, p[0] + PIPE_R + 2])
            y0, y1 = np.searchsorted(Y, [p[1] - PIPE_R - 1, p[1] + PIPE_R + 2])
            z0, z1 = np.searchsorted(Z, [p[2] - PIPE_R - 1, p[2] + PIPE_R + 2])
            sub = np.sqrt((Xf[x0:x1] - p[0]) ** 2 + (Yf[:, y0:y1] - p[1]) ** 2 + (Zf[..., z0:z1] - p[2]) ** 2)
            out[x0:x1, y0:y1, z0:z1] |= sub <= PIPE_R


def build_proxy(X, Y, Z):
    """解析代理 + 弯管 + 红环前的两个泵站罐 → 实心体素数组 (nx, ny, nz)。"""
    out = solid(X, Y, Z)
    paint_pipes(out, X, Y, Z)
    for sx in (-1, 1):
        cx, cz, r = 19.0 * sx, 33.0, 8.0
        rad = np.sqrt((X[:, None] - cx) ** 2 + (Z[None, :] - cz) ** 2)[:, None, :]
        out |= (rad <= r) & (Y[None, :, None] > SLAB_H - 0.5) & (Y[None, :, None] <= 12.0)
    return out
