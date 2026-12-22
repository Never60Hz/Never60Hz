"""Redraws app.ico, tray-red.ico and tray-grey.ico. Usage: icon.py <output folder>. Needs librsvg2-bin and imagemagick.

16 to 28 px are drawn by hand with every line on whole pixels. Larger sizes use the shapes in app/Logo.xaml.
"""
import os, subprocess, sys, tempfile

out = os.path.abspath(sys.argv[1])
os.chdir(tempfile.mkdtemp())

# size: screen (x, y, w, h), its line width, pulse, pulse width, foot, base
SMALL = {
    16: ((3, 3, 10, 8), 1, "M5,7.5 L6.5,7.5 L7.5,5.5 L8.7,9 L9.5,7.5 L11,7.5", .95, (7, 11, 2, 1), (5, 12, 6, 1)),
    20: ((4, 4, 12, 9), 1, "M6,8.5 L7.8,8.5 L9,6.3 L10.8,10.7 L12,8.5 L14,8.5", 1.1, (9, 13, 2, 2), (7, 15, 6, 1)),
    24: ((4, 5, 16, 11), 2, "M7.3,10.5 L9.5,10.5 L11,8.2 L13,12.8 L14.3,10.5 L16.7,10.5", 1.2, (11, 16, 2, 2), (8, 18, 8, 2)),
    28: ((5, 6, 18, 13), 2, "M8.5,12.5 L11,12.5 L12.8,9.7 L15.2,15.3 L16.9,12.5 L19.5,12.5", 1.4, (13, 19, 2, 2), (10, 21, 8, 2)),
}
PATH = ("M15,16 L49,16 A3,3 0 0 1 52,19 L52,40 A3,3 0 0 1 49,43 L15,43 A3,3 0 0 1 12,40 L12,19 A3,3 0 0 1 15,16 Z "
        "M32,43 L32,49 M24,50 L40,50 M18,30 L24,30 L28,23 L34,36 L38,30 L46,30")


def svg(n, color):
    head = f'<svg xmlns="http://www.w3.org/2000/svg" width="{n}" height="{n}" '
    if n not in SMALL:
        return head + (f'viewBox="0 0 64 64"><circle cx="32" cy="32" r="31" fill="{color}"/><path fill="none" stroke="#fff" '
                       f'stroke-width="4.4" stroke-linecap="round" stroke-linejoin="round" d="{PATH}"/></svg>')
    (x, y, w, h), sw, pulse, pw, foot, base = SMALL[n]
    block = lambda r: '<rect x="{}" y="{}" width="{}" height="{}" fill="#fff"/>'.format(*r)
    return head + (f'><circle cx="{n/2}" cy="{n/2}" r="{n/2}" fill="{color}"/>'
                   f'<rect x="{x+sw/2}" y="{y+sw/2}" width="{w-sw}" height="{h-sw}" rx="{sw*.6}" fill="none" stroke="#fff" stroke-width="{sw}"/>'
                   f'<path d="{pulse}" fill="none" stroke="#fff" stroke-width="{pw}" stroke-linejoin="round" stroke-linecap="round"/>'
                   + block(foot) + block(base) + '</svg>')


def icon(name, color, sizes):
    files = []
    for n in sizes:
        subprocess.run(["rsvg-convert", "-o", f"{name}{n}.png"], input=svg(n, color).encode(), check=True)
        files.append(f"{name}{n}.png")
    subprocess.run(["convert", *files, "-depth", "8", "-type", "TrueColorAlpha", os.path.join(out, name + ".ico")], check=True)


tray = [16, 20, 24, 28, 32, 40, 48, 64]
icon("app", "#1F9D63", tray + [96, 128, 256])
icon("tray-red", "#d23f3f", tray)
icon("tray-grey", "#6b7280", tray)
