#!/bin/bash
# Runs a command on Linux (as root) where Wine sees no processors. Without LeaveOutProcessorQuery in ToolManager.cs,
# Picard then stops with KeyError 'Architecture', as it does with Wine 10 on some Intel Macs.
exec unshare -m bash -c 'mount -t tmpfs none /sys/devices/system/cpu && echo > /sys/devices/system/cpu/online && echo 0-3 > /sys/devices/system/cpu/possible && exec "$@"' _ "$@"
