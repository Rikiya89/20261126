using NUnit.Framework;
using Terraforge.Geo;

namespace Terraforge.Tests
{
    public class GeoMathTests
    {
        [TestCase(35.28, 138.62)]
        [TestCase(35.45, 138.92)]
        [TestCase(35.3606, 138.7275)]
        public void WebMercator_ForwardInverse_RoundTrip(double lat, double lon)
        {
            double px = WebMercator.LonToPixel(lon), py = WebMercator.LatToPixel(lat);
            Assert.AreEqual(lon, WebMercator.PixelToLon(px), 1e-10);
            Assert.AreEqual(lat, WebMercator.PixelToLat(py), 1e-10);
        }

        [Test]
        public void Ellipsoid_RadiiAtEquatorAndPole()
        {
            Assert.AreEqual(Ellipsoid.A, Ellipsoid.PrimeVerticalRadius(0), 1e-6);
            Assert.AreEqual(Ellipsoid.A * (1 - Ellipsoid.E2), Ellipsoid.MeridianRadius(0), 1e-6);
            Assert.AreEqual(Ellipsoid.MeridianRadius(System.Math.PI / 2), Ellipsoid.PrimeVerticalRadius(System.Math.PI / 2), 1e-6);
        }
    }
}
