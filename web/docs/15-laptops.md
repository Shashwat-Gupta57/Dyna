# Laptop brands
group: Reference

Dyna shows the system modes your laptop came with, such as Silent, Performance and Turbo. On a PC without its own, it shows Windows' power modes.

| Brand | Modes | Needs permission once |
|---|---|---|
| ASUS | Those of Armoury Crate. Tried on a real laptop | No |
| Lenovo Legion, LOQ, IdeaPad Gaming | Quiet, balanced, performance | Yes |
| Other Lenovo | Those of Lenovo's power service | No |
| HP OMEN, Victus and other HP | HP's own modes | Yes |
| Samsung Galaxy Book | Those of Samsung Settings | No |

Only ASUS has been tried on a real laptop so far. The others are built from what is known about them, so the first run on yours is still a test. If something is off, [tell us](https://github.com/Shashwat-Gupta57/Dyna/issues) with your model.

Where permission is needed, Dyna installs a small helper that can do nothing but read and set the mode. Dyna itself stays a normal program without administrator rights.

### Temperature and fans
On ASUS laptops with Armoury Crate, Dyna can also read how hot the CPU is and how fast the fans turn. It looks every 15 seconds, and the sensor island tells you when the CPU reaches the temperature you chose in {Notifications > Sensor alerts}, or when the fans are at full speed.

No laptop says how fast its fans can turn. So the highest speed Dyna has ever seen on yours counts as full, once it has lasted a few minutes. During games and films in full screen it waits, and tells you afterwards if it is still so.
