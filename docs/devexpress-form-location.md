# Draft for the DevExpress Support Center

Not sent. Martin sends it (Support Center, product "PDF Document API for .NET"). Everything below the line can be pasted as
it is. No existing ticket was found on 2026-12-26.

---

**Subject:** DevExpress.Docs.Pdf: FormFragment.Location is the corner of the template's Bounds after loading, not the location on the page

**Version:** DevExpress.Docs.Pdf 26.2.3, .NET 10, Windows 11

Hello,

When a PDF is loaded, `FormFragment.Location` does not hold the place where the form is drawn. It holds the corner of the
form template's own `Bounds`, so a form that is drawn in several places reports the same location every time. The
documentation describes the property as "the location of the form fragment on a page", and it works that way when I create a
`FormFragment` myself.

**Steps to reproduce** (console application, only the DevExpress.Docs.Pdf package):

```csharp
using System.Drawing;
using DevExpress.Docs.Pdf;

// 1. Create a page with the same form template in two places.
using (var document = new PdfDocument())
{
    var page = new Page();
    document.Pages.Add(page);
    var template = new FormTemplate { Bounds = new RectangleF(0, 0, 100, 20) };
    template.AddTextFragment("inside", 5, 5);
    page.Fragments.Add(new FormFragment(template) { Location = new PointF(72, 700) });
    page.Fragments.Add(new FormFragment(template) { Location = new PointF(300, 400) });
    using var output = File.Create("form.pdf");
    document.Save(output);
}

// 2. Load it again.
using (var input = File.OpenRead("form.pdf"))
using (var document = new PdfDocument(input))
{
    var forms = document.Pages[0].Fragments.OfType<FormFragment>().ToList();
    foreach (var form in forms) Console.WriteLine($"Location after loading: {form.Location}");

    // 3. Move the first form 10 points to the right and save.
    forms[0].Location = new PointF(forms[0].Location.X + 10, forms[0].Location.Y);
    using var output = File.Create("changed.pdf");
    document.Save(output);
}
```

**Expected result**

```
Location after loading: {X=72, Y=700}
Location after loading: {X=300, Y=400}
```

**Actual result**

```
Location after loading: {X=0, Y=0}
Location after loading: {X=0, Y=0}
```

The saved file itself is right: its content stream has `1 0 0 1 72 700 cm` and `1 0 0 1 300 400 cm`.

Step 3 shows something that may be related: the new location is not written. In `changed.pdf` the first form is still drawn
with `1 0 0 1 72 700 cm`.

**Possible cause:** in the 26.2.3 sources, `FormFragmentLoader.ProcessFormElement` first applies the transformation matrix to
the fragment and then sets `Location` to the corner of the form element's bounds, which overwrites the offset of the matrix.

**Why it matters:** we read the fragments to rebuild the text of a page in reading order. Text inside a form ends up in the
wrong place, and no public member gives the right one.

Questions:

1. Can you confirm this, and in which version will it be fixed?
2. Is there a supported way to get the position of a loaded form until then?

Thank you.
