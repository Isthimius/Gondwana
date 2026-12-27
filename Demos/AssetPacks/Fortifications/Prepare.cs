using System.Xml.Linq;

// Run from this directory with .NET 10. Keep the source tree unchanged.
var destination = Directory.CreateTempSubdirectory("harbor-watch-").FullName;
var source = Directory.CreateDirectory(Path.Combine(destination, "Source")).FullName;

foreach (var file in Directory.EnumerateFiles("Source"))
    File.Copy(file, Path.Combine(source, Path.GetFileName(file)));

var svg = XDocument.Load("harbor.svg");
var image = svg.Descendants(XName.Get("image", "http://www.w3.org/2000/svg")).Single();
var png = Convert.FromBase64String(image.Attribute("href")!.Value.Split(',')[1]);
File.WriteAllBytes(Path.Combine(source, "harbor.png"), png);
File.Copy(Path.Combine("Consumer", "ports.gscn"), Path.Combine(destination, "ports.gscn"));
Console.WriteLine(destination);
