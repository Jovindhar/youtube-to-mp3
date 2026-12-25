# Only unused code is left out, which saves about 20 MB. Names stay, so that error reports remain readable.
-dontobfuscate
-keep class com.yausername.** { *; }
-keep class com.fasterxml.jackson.** { *; }
# Parts of Java that Android doesn't have, and that are not used here.
-dontwarn java.beans.**
-dontwarn org.slf4j.**
-dontwarn org.w3c.dom.bootstrap.**
