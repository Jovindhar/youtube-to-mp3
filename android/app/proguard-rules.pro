# Leaves out unused code, which saves about 20 MB. Names stay, so that error reports remain readable.
# The libraries below find their own classes by name, and crash when some are missing.
-dontobfuscate
-keep class com.yausername.** { *; }
-keep class com.fasterxml.jackson.** { *; }
-keep class org.apache.commons.compress.archivers.zip.** { *; }
-keep class org.apache.commons.io.** { *; }
# Parts of Java that Android doesn't have, and that are not used here.
-dontwarn java.beans.**
-dontwarn org.w3c.dom.bootstrap.**
