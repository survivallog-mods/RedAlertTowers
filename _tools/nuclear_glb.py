"""作者生成的核电站 3D 模型（GLB）→ 游戏用数据：网格二进制 + 贴图，交给 EGNuclearReactorGlb.BuildBundle 打包。

原始模型约 200 万面、77 MB，先用 glTF Toolkit 减面（Node；贴图不缩，保持 4096）：
  npx --yes @gltf-transform/cli@4 simplify <原始.glb> s.glb --ratio 0.05 --error 0.01   # 保留 5% 顶点（约 10 万面），UV 与法线跟着走
再跑本脚本：
  python -I _tools/nuclear_glb.py s.glb

产物（_tools/EGAssets/Assets/NuclearReactorExternal/glb/）：
  reactor.mesh      'NRMX' + uint32 顶点数 + uint32 索引数 + 每顶点 (float3 位置, float3 法线, float2 UV) + uint32 索引
  basecolor.jpg     底色贴图（保持原尺寸，不缩）
  normal.jpg        法线贴图（保持原尺寸，导入时缩到 1024）
  mask.jpg          1024：R = 金属度、G = 粗糙度（取自模型自带的金属度/粗糙度贴图；弯管等约 12% 的面是金属，
                    专用材质据此把金属部分画成深色底 + 主光高光——原预览里弯管的深蓝就是这么来的）
坐标处理：glTF（右手系、Y 向上）→ Unity（左手系），(x, y, z) → (x, y, -z) 并翻转三角形绕序，UV 的 v 取反；
再绕竖轴转 YAW（让原图的视角对上游戏相机——相机在 -Z 一侧），平移到占地中心落在原点、地面 y=0，等比缩放到占地宽 TARGET 米。
"""
import json
import os
import struct
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'EGAssets', 'Assets', 'NuclearReactorExternal', 'glb')
YAW = 0.0                       # 度：模型绕竖轴的偏转
TARGET = 3.0                    # 米：占地（旋转后包围盒的 X/Z 较大者）

CT = {5120: 'i1', 5121: 'u1', 5122: '<i2', 5123: '<u2', 5125: '<u4', 5126: '<f4'}
NC = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}


def main():
    rest = sys.argv[1:]                      # 用法：nuclear_glb.py <s.glb> [--out <目录>]
    out_dir = OUT
    if '--out' in rest:
        i = rest.index('--out')
        out_dir = os.path.abspath(rest[i + 1])
        del rest[i:i + 2]
    src = [a for a in rest if not a.startswith('--')][0]
    b = open(src, 'rb').read()
    clen, = struct.unpack_from('<I', b, 12)
    j = json.loads(b[20:20 + clen])
    off = 20 + clen
    blen, = struct.unpack_from('<I', b, off)
    data = b[off + 8:off + 8 + blen]

    def accessor(i):
        a = j['accessors'][i]
        bv = j['bufferViews'][a['bufferView']]
        dt = np.dtype(CT[a['componentType']])
        n = NC[a['type']]
        start = bv.get('byteOffset', 0) + a.get('byteOffset', 0)
        stride = bv.get('byteStride')
        if stride and stride != dt.itemsize * n:                # 交错存放的顶点数据
            return np.stack([np.frombuffer(data, dt, n, start + k * stride) for k in range(a['count'])])
        return np.frombuffer(data, dt, a['count'] * n, start).reshape(a['count'], n)

    prims = [p for m in j['meshes'] for p in m['primitives']]
    if len(prims) != 1 or 'indices' not in prims[0]:
        raise SystemExit('只支持单个带索引的图元，实际 %d 个' % len(prims))
    p = prims[0]
    at = p['attributes']
    if set(at) != {'POSITION', 'NORMAL', 'TEXCOORD_0'}:
        raise SystemExit('顶点属性不符: %s' % list(at))
    pos = accessor(at['POSITION']).astype(np.float64) * np.array([1, 1, -1])
    nrm = accessor(at['NORMAL']).astype(np.float64) * np.array([1, 1, -1])
    uv = accessor(at['TEXCOORD_0']).astype(np.float64)
    idx = accessor(p['indices']).reshape(-1, 3).astype(np.int64)[:, [0, 2, 1]]
    uv[:, 1] = 1.0 - uv[:, 1]

    t = np.radians(YAW)
    c, s = np.cos(t), np.sin(t)
    rot = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    pos = pos @ rot.T
    nrm = nrm @ rot.T
    lo, hi = pos.min(0), pos.max(0)
    k = TARGET / max(hi[0] - lo[0], hi[2] - lo[2])
    pos = (pos - np.array([(lo[0] + hi[0]) / 2, lo[1], (lo[2] + hi[2]) / 2])) * k

    os.makedirs(out_dir, exist_ok=True)
    verts = np.empty((len(pos),), dtype=[('p', '<f4', 3), ('n', '<f4', 3), ('t', '<f4', 2)])
    verts['p'], verts['n'], verts['t'] = pos, nrm, uv
    mesh_path = os.path.join(out_dir, 'reactor.mesh')
    with open(mesh_path, 'wb') as f:
        f.write(b'NRMX' + struct.pack('<II', len(pos), idx.size))
        f.write(verts.tobytes())
        f.write(idx.astype('<u4').tobytes())

    def image_of(tex_index):
        im = j['images'][j['textures'][tex_index]['source']]
        bv = j['bufferViews'][im['bufferView']]
        o = bv.get('byteOffset', 0)
        return Image.open(__import__('io').BytesIO(data[o:o + bv['byteLength']]))

    mat = j['materials'][p['material']]
    pbr = mat.get('pbrMetallicRoughness', {})
    base = image_of(pbr['baseColorTexture']['index']).convert('RGB')
    base.save(os.path.join(out_dir, 'basecolor.jpg'), quality=95)
    image_of(mat['normalTexture']['index']).convert('RGB').save(os.path.join(out_dir, 'normal.jpg'), quality=95)
    mr = image_of(pbr['metallicRoughnessTexture']['index']).convert('RGB')      # glTF：G = 粗糙度、B = 金属度
    mask = Image.merge('RGB', (mr.getchannel('B'), mr.getchannel('G'), Image.new('L', mr.size, 0))).resize((1024, 1024), Image.LANCZOS)
    mask.save(os.path.join(out_dir, 'mask.jpg'), quality=92)

    print('顶点 %d，三角形 %d，缩放 ×%.3f' % (len(pos), len(idx), k))
    print('包围盒 min %s max %s' % (np.round(pos.min(0), 3), np.round(pos.max(0), 3)))
    print('->', os.path.normpath(out_dir))


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    main()
