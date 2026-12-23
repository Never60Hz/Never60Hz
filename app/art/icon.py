"""Redraws app.ico, tray-n60.ico and tray-n60-warning.ico from the drawings in this folder. Usage: icon.py <output folder>. Needs librsvg2-bin and imagemagick.

logo.svg is the full logo, for 48 px and up. Below that its words can't be read, so n60.svg is used instead.
"""
import os, subprocess, sys, tempfile

here, out = os.path.dirname(os.path.abspath(__file__)), os.path.abspath(sys.argv[1])
TRAY = [16, 20, 24, 28, 32, 40, 48, 64]


def icon(name, drawings):
    """drawings: (size, svg) pairs"""
    with tempfile.TemporaryDirectory() as tmp:
        files = []
        for n, svg in drawings:
            files.append(os.path.join(tmp, f"{n}.png"))
            subprocess.run(["rsvg-convert", "-w", str(n), "-h", str(n), "-o", files[-1], os.path.join(here, svg)], check=True)
        subprocess.run(["convert", *files, "-depth", "8", "-type", "TrueColorAlpha", os.path.join(out, name + ".ico")], check=True)


# 30, 36, 60 and 72 are what Windows asks for at 125% and 150% scaling, so nothing gets stretched there.
icon("app", [(n, "n60.svg") for n in (16, 20, 24, 28, 30, 32, 36, 40)] + [(n, "logo.svg") for n in (48, 60, 64, 72, 96, 128, 256)])
icon("tray-n60", [(n, "n60.svg") for n in TRAY])
icon("tray-n60-warning", [(n, "n60-warning.svg") for n in TRAY])
