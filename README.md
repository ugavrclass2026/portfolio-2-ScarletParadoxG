# portfolio-2-ScarletParadoxG
Portfolio 2 — ScarletParadoxG

Charlie Bragg
![headshot](headshot.png)

# Bio

I'm Charlie, a 4th year comp sci major. I have a particular fondness for game design and mechanical interaction, so these demos are examples of the skills I've learned over the years, as well as the new understanding I've gained with VR. I always try to focus on creating systems that are engaging and interesting, so I hope these games are a good showcase of that! 

# Demos

| Demo | Link | Video | Purpose |
|---|---|---|---|
| Demo5 | https://github.com/ugavrclass2026/portfolio-2-ScarletParadoxG/releases/tag/demo5 | https://youtu.be/I-EOFKibvuI | Showcases AI personalities and emotive Avatars with motion tracking. |
| Demo6 | https://scarletparadoxg.github.io | https://www.youtube.com/watch?v=RQ_8mfn7ObQ | Showcases how mixed reality can interact with physical surfaces and use directional audio to direct user in AR space.  |

# AI Tooling
I used Claude AI's pro plan connected to the built-in Unity CLI that allowed it to directly build and test scenes. I issued commands through Claud's desktop application. I used opus 5.5.

For each demo, I started by creating an in depth document detailing what exactly I wanted the demo to be. This was not only to help myself figure out what I wanted, but also to have something to provide the AI as instruction for what to do. These documents included images, lists, and specification for how each demo should be made.

For example, my initial instructions for demo5 included:

"...In this application, the user sits in a chair across from a visitor’s window. The user has a robot avatar which has motion tracking, and they can see themselves moving in the reflection of the window. On the other side of the window, the robot criminal can be seen sitting across from the user. By picking up a phone on the right of the booth, the user can talk to the robot. Their voice will be recorded and used to generate an in character response from the robot, who will respond with a voice generated response with a filter put on it to make it seem like the voice is coming from the phone. The user may have conversations with the robot, asking about its history and adventures it may have been on..."

I would always tell the AI to wait before doing the first build, and instead ask clarifying questions about my instructions. This helped immensely in helping direct the AI in the direction I wanted it to go.

Afterward, I would scan through what the AI made to look for any obvious errors and tweak code I thought had issues. I would build, test the application, and repeatably playtest, noting down anything I wanted to fix. I would than instruct the AI to fix the issues, and repeated the test and fix loop until I was satisfied with the result. This usually took 5-6 iterations until I was satisfied with the result.

Examples:

1.

"Some fixes:

-Sam does not hold the phone properly, instead raising his arm way up high.

-Sam's expressions are great, but he should also have lip sync with his speech if possible.

-Sam is a tiny bit quiet, make him just a tad louder.

-Make trigger or grip work for grabbing the phone."

2.

"Make these changes:

-rifts on desks can have their tunnels be seen through the desk. I don't know if this issue can be fixed, but let me know.

-Difficulty ramps a bit to slow, mostly because the amount of rifts is kept too small even after time passes.

-Make all ghosts types the same color, make them visually distinct some other way, not just by size."

