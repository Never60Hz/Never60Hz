"""Prints before-you-install.txt for a GitHub page. Usage: before_you_install.py <name> <owner/repo>"""
import os, sys

name, repo = sys.argv[1:3]
path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "before-you-install.txt")
print("## Before you install\n")
print(open(path, encoding="utf-8").read().strip().replace("{NAME}", name).replace("{PAGE}", f"github.com/{repo}"))
