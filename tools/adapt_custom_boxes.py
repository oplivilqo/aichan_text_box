import os
import yaml
from PIL import Image

SRC_DIR = r"c:\Users\oplivilqo\Desktop\图像"
REPO_DIR = r"c:\Users\oplivilqo\Desktop\Manosaba TextBox\aichan_text_box"
SHADER_DIR = os.path.join(REPO_DIR, "assets", "shader")
CHARA_DIR = os.path.join(REPO_DIR, "assets", "chara")

# 每个角色变色部分在 810x390 名字框坐标系中的中心 X，以及期望徽章高度
# (mode, target_x, target_badge_h)
NAMEBOX_TARGETS = {
    "claude":   ("cx",   278, 281),  # 已验收
    "deepseek": ("left", 148, 207),  # 再左移 12px (160->148)
    "gemini":   ("cx",   278, 365),  # 再继续放大 (335->365)
    "glm":      ("cx",   251, 255),  # 已验收
    "qwen":     ("cx",   278, 260),  # 已验收
    "kimi":     ("cx",   404, 285),  # 再放大 (250->285)
    "gpt":      ("cx",   558, 210),  # 已验收
}


def adapt_namebox(src_path: str, dst_path: str, mode: str, target_x: int, target_badge_h: int):
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    alpha = im.getchannel("A")
    apx = alpha.load()

    # 1. 先粗定位横线 Y，再在横线带之外找徽章的真实完整左右边界（绝不裁掉鲸鱼尖端/星芒尖角！）
    coarse_cols = [x for x in range(w) if sum(1 for y in range(h) if apx[x, y] > 40) > max(35, int(h * 0.05))]
    if not coarse_cols:
        im.resize((810, 390), Image.Resampling.LANCZOS).save(dst_path, "WEBP", quality=94, method=4)
        return

    c_left, c_right = coarse_cols[0], coarse_cols[-1]
    non_badge_xs = [x for x in range(0, w, 3) if x < c_left - 30 or x > c_right + 30]
    best_line_y = int(h * 0.65)
    best_line_cnt = -1
    for y in range(h):
        cnt = sum(1 for x in non_badge_xs if apx[x, y] > 25)
        if cnt > best_line_cnt:
            best_line_cnt = cnt
            best_line_y = y

    # 2. 在横线带 (best_line_y ± 16px) 之外扫描所有不透明像素，得到 100% 完整的徽章真实边界（含最细尖角）
    line_excl = max(14, int(h * 0.02))
    badge_cols = [
        x for x in range(w)
        if any(apx[x, y] > 25 for y in range(h) if abs(y - best_line_y) > line_excl)
    ]
    b_left, b_right = badge_cols[0], badge_cols[-1]
    badge_rows = [
        y for y in range(h)
        if abs(y - best_line_y) > line_excl and any(apx[x, y] > 25 for x in range(b_left, b_right + 1, 2))
    ]
    b_top, b_bottom = badge_rows[0], badge_rows[-1]
    b_h = max(1, b_bottom - b_top)
    b_cx = (b_left + b_right) / 2.0

    # 3. 缩放到和原版名字框 (~260px) 齐平的黄金尺寸
    scale = target_badge_h / float(b_h)
    new_w = max(1, int(round(w * scale)))
    new_h = max(1, int(round(h * scale)))
    scaled = im.resize((new_w, new_h), Image.Resampling.LANCZOS)
    spx = scaled.load()

    sb_left = int(round(b_left * scale))
    sb_right = int(round(b_right * scale))
    sb_cx = b_cx * scale
    s_line_y = int(round(best_line_y * scale))

    # 4. 采样一条干净的 1px 竖直横线切片（从徽章外部取 alpha 最强的一列）
    line_band = 10
    sample_x = None
    best_col_sum = -1
    for x in range(0, new_w):
        if sb_left - 8 <= x <= sb_right + 8:
            continue
        col_sum = sum(spx[x, y][3] for y in range(max(0, s_line_y - line_band), min(new_h, s_line_y + line_band + 1)))
        if col_sum > best_col_sum:
            best_col_sum = col_sum
            sample_x = x

    line_slice = []
    if sample_x is not None and best_col_sum > 20:
        for dy in range(-line_band, line_band + 1):
            sy = s_line_y + dy
            if 0 <= sy < new_h:
                line_slice.append((dy, spx[sample_x, sy]))

    # 5. 合成到标准 810x390 画布：徽章中心对齐 target_cx，横线对齐 y = 268
    canvas = Image.new("RGBA", (810, 390), (0, 0, 0, 0))
    cpx = canvas.load()

    dx = int(round(target_x - sb_left)) if mode == "left" else int(round(target_x - sb_cx))
    dy = 268 - s_line_y

    # 先铺底线（左起 x = 135，右至 x = 755，右侧 60px 柔淡收尾；彻底裁掉左边多余的线）
    if line_slice:
        line_start_x = 135
        line_end_x = 755
        fade_len = 60
        for x in range(line_start_x, line_end_x):
            fade = 1.0
            if x < line_start_x + 25:
                fade = (x - line_start_x) / 25.0
            elif x > line_end_x - fade_len:
                fade = (line_end_x - x) / float(fade_len)
            for off_y, (r, g, b, a) in line_slice:
                cy = 268 + off_y
                if 0 <= cy < 390 and a > 0:
                    na = int(round(a * fade))
                    if na > 0:
                        cpx[x, cy] = (r, g, b, na)

    # 再把徽章本体（含穿过徽章内部的那段线）叠贴上去
    badge_crop_left = max(0, sb_left - 6)
    badge_crop_right = min(new_w, sb_right + 7)
    badge_part = scaled.crop((badge_crop_left, 0, badge_crop_right, new_h))
    canvas.alpha_composite(badge_part, (dx + badge_crop_left, dy))

    canvas.save(dst_path, "WEBP", quality=94, method=4)
    print(f"[NAMEBOX] {os.path.basename(dst_path):22s} {mode}->{target_x} scale={scale:.3f}")


def adapt_textbox(src_path: str, dst_path: str):
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    alpha = im.getchannel("A")
    apx = alpha.load()

    # 找到文本框不透明主体的顶边（顶部分割横线所在 Y），让横线精准落在 y = 325（台词第一行 y=355 的上方，绝不穿过台词）
    top_y = 0
    for y in range(h):
        opaque_cnt = sum(1 for x in range(0, w, 4) if apx[x, y] > 35)
        if opaque_cnt > (w // 4) * 0.25:
            top_y = y
            break

    # 裁掉顶部纯透明空行，只保留从横线到底部的有效暗底栏，拉宽到 2560、高度精准铺满 y = 325..854 (529px)
    valid = im.crop((0, max(0, top_y - 4), w, h))
    target_h = 854 - 322  # 532px，横线稳稳停在 y ≈ 325
    resized = valid.resize((2560, target_h), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (2560, 854), (0, 0, 0, 0))
    canvas.alpha_composite(resized, (0, 854 - target_h))

    canvas.save(dst_path, "WEBP", quality=92, method=4)
    print(f"[TEXTBOX] {os.path.basename(dst_path):22s} top_y={top_y} -> aligned y=325..854")


def main():
    for cid, (mode, target_x, target_h) in NAMEBOX_TARGETS.items():
        nb_src = os.path.join(SRC_DIR, f"{cid}_名字框.png")
        tb_src = os.path.join(SRC_DIR, f"{cid}_文本框.png")
        nb_name = f"{cid}_名字框.webp"
        tb_name = f"{cid}_文本框.webp"

        if os.path.isfile(nb_src):
            adapt_namebox(nb_src, os.path.join(SHADER_DIR, nb_name), mode, target_x, target_h)
        if os.path.isfile(tb_src):
            adapt_textbox(tb_src, os.path.join(SHADER_DIR, tb_name))

        meta_path = os.path.join(CHARA_DIR, cid, "meta.yml")
        with open(meta_path, "r", encoding="utf-8") as f:
            meta = yaml.safe_load(f)
        meta["namebox_overlay"] = nb_name
        meta["textbox_overlay"] = tb_name
        with open(meta_path, "w", encoding="utf-8") as f:
            yaml.safe_dump(meta, f, allow_unicode=True, sort_keys=False)

    print("ALL_7_CUSTOM_BOXES_ADAPTED")


if __name__ == "__main__":
    main()
